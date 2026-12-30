using System.Threading.RateLimiting;
using System.Diagnostics;
using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Models;
using Bivzy.Api.Features.Invoices.Services;
using Bivzy.Api.Features.Webhooks;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Models;
using Bivzy.Api.Features.Webhooks.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Bivzy.Api.Infrastructure;

public sealed record ApiInfrastructureSettings(bool HooksUsesSqlite);

public static class ApiInfrastructure
{
    public static ApiInfrastructureSettings AddBivzyInfrastructure(
        this WebApplicationBuilder builder)
    {
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
        });

        ConfigureDataProtection(builder);
        ConfigureHttpServices(builder);
        ConfigureAuthentication(builder);
        var hooksUsesSqlite = ConfigureDatabases(builder);

        return new ApiInfrastructureSettings(hooksUsesSqlite);
    }

    public static void UseBivzyInfrastructure(this WebApplication app)
    {
        app.Use(async (context, next) =>
        {
            var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault();
            if (string.IsNullOrWhiteSpace(correlationId))
            {
                correlationId = Guid.NewGuid().ToString("N");
            }
            context.TraceIdentifier = correlationId;
            context.Response.Headers["X-Correlation-ID"] = correlationId;

            var stopwatch = Stopwatch.StartNew();
            try
            {
                await next();
            }
            finally
            {
                stopwatch.Stop();
                app.Logger.LogInformation(
                    "HTTP {Method} {Path} responded {StatusCode} in {ElapsedMs} ms correlationId={CorrelationId}",
                    context.Request.Method,
                    context.Request.Path.Value,
                    context.Response.StatusCode,
                    stopwatch.ElapsedMilliseconds,
                    correlationId);
            }
        });
        app.UseExceptionHandler();
        app.UseStatusCodePages();
        app.UseForwardedHeaders();
        app.UseHttpsRedirection();
        app.UseCors("BivzyClients");
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();

        if (app.Environment.IsDevelopment())
        {
            app.MapOpenApi();
        }

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = check => check.Name == "self"
        });
        app.MapHealthChecks("/health/ready");
    }

    public static async Task MigrateBivzyDatabasesAsync(
        this WebApplication app,
        ApiInfrastructureSettings settings)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var invoiceDb = scope.ServiceProvider.GetRequiredService<InvoiceDbContext>();
        await invoiceDb.Database.MigrateAsync();

        var hooksDb = scope.ServiceProvider.GetRequiredService<HooksDbContext>();
        if (settings.HooksUsesSqlite)
        {
            await hooksDb.Database.EnsureCreatedAsync();
            await EnsureSqliteHookExtensionsAsync(hooksDb);
        }
        else
        {
            await hooksDb.Database.MigrateAsync();
        }
    }

    private static void ConfigureDataProtection(WebApplicationBuilder builder)
    {
        var keysPath = builder.Configuration["DataProtection:KeysPath"]
            ?? "App_Data/DataProtection-Keys";
        if (!Path.IsPathRooted(keysPath))
        {
            keysPath = Path.Combine(builder.Environment.ContentRootPath, keysPath);
        }

        Directory.CreateDirectory(keysPath);
        builder.Services.AddDataProtection()
            .SetApplicationName("Bivzy.Api")
            .PersistKeysToFileSystem(new DirectoryInfo(keysPath));
    }

    private static void ConfigureHttpServices(WebApplicationBuilder builder)
    {
        builder.Services.AddOpenApi();
        builder.Services.AddValidation();
        builder.Services.AddProblemDetails();
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy("capture", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            options.AddPolicy("auth", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 10,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            options.AddPolicy("write", context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
        });

        builder.Services.AddSingleton<DatabaseHealthCheck>();
        builder.Services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy())
            .AddCheck<DatabaseHealthCheck>("databases");
        builder.Services.AddCors(options =>
            options.AddPolicy("BivzyClients", policy =>
                policy.WithOrigins(
                        "https://hooks.bivzy.com",
                        "https://invoice.bivzy.com",
                        "http://localhost:4200")
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials()));

        builder.Services.AddSignalR();
        builder.Services.AddSingleton<WebhookStore>();
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddScoped<IWebhookCaptureService, WebhookCaptureService>();
        builder.Services.AddScoped<IHookAuthenticationService, HookAuthenticationService>();
        builder.Services.AddScoped<HookAccessService>();
        builder.Services.AddScoped<IPasswordHasher<HookUser>, PasswordHasher<HookUser>>();
        builder.Services.AddScoped<IInvoiceAuthenticationService, InvoiceAuthenticationService>();
        builder.Services.AddScoped<IPasswordHasher<InvoiceUser>, PasswordHasher<InvoiceUser>>();
        builder.Services.AddHostedService<WebhookCleanupService>();
        builder.Services.AddHttpClient(nameof(RazorpayBillingService));
        builder.Services.Configure<RazorpayOptions>(builder.Configuration.GetSection("Razorpay"));
        if (!builder.Environment.IsDevelopment())
        {
            var freeLaunchEnabled = HooksLaunchOptions.IsFreeLaunchEnabled(builder.Configuration);
            builder.Services.AddOptions<RazorpayOptions>()
                .Bind(builder.Configuration.GetSection("Razorpay"))
                .Validate(
                    options => freeLaunchEnabled ||
                        (!string.IsNullOrWhiteSpace(options.KeyId) &&
                         !string.IsNullOrWhiteSpace(options.KeySecret) &&
                         !string.IsNullOrWhiteSpace(options.PlanId) &&
                         !string.IsNullOrWhiteSpace(options.WebhookSecret)),
                    "Razorpay billing configuration is required when the free launch is disabled.")
                .ValidateOnStart();
        }
        builder.Services.AddScoped<RazorpayBillingService>();
    }

    private static void ConfigureAuthentication(WebApplicationBuilder builder)
    {
        builder.Services.AddAuthentication("HookBearer")
            .AddScheme<AuthenticationSchemeOptions, HookAuthenticationHandler>("HookBearer", _ => { })
            .AddScheme<AuthenticationSchemeOptions, InvoiceCookieAuthenticationHandler>(
                InvoiceCookieAuthenticationHandler.SchemeName,
                _ => { });
        builder.Services.AddAuthorization(options =>
            options.AddPolicy(
                InvoiceCookieAuthenticationHandler.PolicyName,
                policy => policy
                    .AddAuthenticationSchemes(InvoiceCookieAuthenticationHandler.SchemeName)
                    .RequireAuthenticatedUser()));
    }

    private static bool ConfigureDatabases(WebApplicationBuilder builder)
    {
        var invoiceConnectionString = builder.Configuration.GetConnectionString("Invoices")
            ?? throw new InvalidOperationException(
                "The Invoices connection string is not configured.");
        var invoiceSqlite = new SqliteConnectionStringBuilder(invoiceConnectionString);
        if (!Path.IsPathRooted(invoiceSqlite.DataSource))
        {
            invoiceSqlite.DataSource = Path.Combine(
                builder.Environment.ContentRootPath,
                invoiceSqlite.DataSource);
        }

        EnsureDatabaseDirectory(invoiceSqlite.DataSource);
        builder.Services.AddDbContext<InvoiceDbContext>(options =>
            options.UseSqlite(invoiceSqlite.ToString()));
        builder.Services.AddScoped<IInvoiceService, InvoiceService>();

        var hooksConnectionString = builder.Configuration.GetConnectionString("Hooks");
        if (string.IsNullOrWhiteSpace(hooksConnectionString))
        {
            if (!builder.Environment.IsDevelopment())
            {
                throw new InvalidOperationException(
                    "The Hooks PostgreSQL connection string is required in non-development environments.");
            }

            hooksConnectionString = "Data Source=App_Data/hooks.db";
        }

        var hooksUsesSqlite = builder.Environment.IsDevelopment()
            && hooksConnectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);
        if (hooksUsesSqlite)
        {
            var hooksSqlite = new SqliteConnectionStringBuilder(hooksConnectionString);
            if (!Path.IsPathRooted(hooksSqlite.DataSource))
            {
                hooksSqlite.DataSource = Path.Combine(
                    builder.Environment.ContentRootPath,
                    hooksSqlite.DataSource);
            }

            EnsureDatabaseDirectory(hooksSqlite.DataSource);
            builder.Services.AddDbContext<HooksDbContext>(options =>
                options.UseSqlite(hooksSqlite.ToString()));
        }
        else
        {
            builder.Services.AddDbContext<HooksDbContext>(options =>
                options.UseNpgsql(hooksConnectionString));
        }

        return hooksUsesSqlite;
    }

    private static async Task EnsureSqliteHookExtensionsAsync(HooksDbContext hooksDb)
    {
        await hooksDb.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "FreeEvents" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_FreeEvents" PRIMARY KEY,
                "HookId" TEXT NOT NULL,
                "ReceivedAt" TEXT NOT NULL,
                "Method" TEXT NOT NULL,
                "Path" TEXT NOT NULL,
                "QueryString" TEXT NOT NULL,
                "HeadersJson" TEXT NOT NULL,
                "ContentType" TEXT NOT NULL,
                "Body" BLOB NOT NULL,
                "RemoteIpAddress" TEXT NOT NULL
            );
            """);
        await hooksDb.Database.ExecuteSqlRawAsync("""
            CREATE INDEX IF NOT EXISTS "IX_FreeEvents_HookId_ReceivedAt"
            ON "FreeEvents" ("HookId", "ReceivedAt");
            """);
        await hooksDb.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS "BillingEvents" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_BillingEvents" PRIMARY KEY,
                "ProviderEventId" TEXT NOT NULL,
                "EventName" TEXT NOT NULL,
                "ProviderSubscriptionId" TEXT NOT NULL,
                "ReceivedAt" TEXT NOT NULL
            );
            """);
        await hooksDb.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_BillingEvents_ProviderEventId"
            ON "BillingEvents" ("ProviderEventId");
            """);
        await hooksDb.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_Subscriptions_ProviderSubscriptionId"
            ON "Subscriptions" ("ProviderSubscriptionId");
            """);
    }

    private static void EnsureDatabaseDirectory(string dataSource)
    {
        var directory = Path.GetDirectoryName(dataSource);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
