using System.Threading.RateLimiting;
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

    private static void EnsureDatabaseDirectory(string dataSource)
    {
        var directory = Path.GetDirectoryName(dataSource);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }
}
