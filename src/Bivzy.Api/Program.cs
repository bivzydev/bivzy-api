using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Endpoints;
using Bivzy.Api.Features.Invoices.Models;
using Bivzy.Api.Features.Invoices.Services;
using Bivzy.Api.Features.Webhooks;
using Bivzy.Api.Features.Webhooks.Data;
using Bivzy.Api.Features.Webhooks.Endpoints;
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
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? "App_Data/DataProtection-Keys";
if (!Path.IsPathRooted(dataProtectionKeysPath))
{
    dataProtectionKeysPath = Path.Combine(builder.Environment.ContentRootPath, dataProtectionKeysPath);
}

Directory.CreateDirectory(dataProtectionKeysPath);
builder.Services.AddDataProtection()
    .SetApplicationName("Bivzy.Api")
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath));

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
        policy.WithOrigins("https://hooks.bivzy.com", "https://invoice.bivzy.com", "http://localhost:4200")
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

var connectionString = builder.Configuration.GetConnectionString("Invoices")
    ?? throw new InvalidOperationException("The Invoices connection string is not configured.");
var sqliteConnection = new SqliteConnectionStringBuilder(connectionString);
if (!Path.IsPathRooted(sqliteConnection.DataSource))
{
    sqliteConnection.DataSource = Path.Combine(builder.Environment.ContentRootPath, sqliteConnection.DataSource);
}

var databaseDirectory = Path.GetDirectoryName(sqliteConnection.DataSource);
if (!string.IsNullOrEmpty(databaseDirectory))
{
    Directory.CreateDirectory(databaseDirectory);
}

builder.Services.AddDbContext<InvoiceDbContext>(options =>
    options.UseSqlite(sqliteConnection.ToString()));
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

var hooksUsesSqlite = builder.Environment.IsDevelopment() &&
    hooksConnectionString.StartsWith("Data Source=", StringComparison.OrdinalIgnoreCase);
if (hooksUsesSqlite)
{
    var hooksSqlite = new SqliteConnectionStringBuilder(hooksConnectionString);
    if (!Path.IsPathRooted(hooksSqlite.DataSource))
    {
        hooksSqlite.DataSource = Path.Combine(builder.Environment.ContentRootPath, hooksSqlite.DataSource);
    }

    var hooksDirectory = Path.GetDirectoryName(hooksSqlite.DataSource);
    if (!string.IsNullOrEmpty(hooksDirectory))
    {
        Directory.CreateDirectory(hooksDirectory);
    }

    builder.Services.AddDbContext<HooksDbContext>(options => options.UseSqlite(hooksSqlite.ToString()));
}
else
{
    builder.Services.AddDbContext<HooksDbContext>(options => options.UseNpgsql(hooksConnectionString));
}

var app = builder.Build();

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

await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<InvoiceDbContext>();
    await dbContext.Database.MigrateAsync();
    var hooksDbContext = scope.ServiceProvider.GetRequiredService<HooksDbContext>();
    if (hooksUsesSqlite)
    {
        await hooksDbContext.Database.EnsureCreatedAsync();
    }
    else
    {
        await hooksDbContext.Database.MigrateAsync();
    }
}

app.MapInvoiceEndpoints();
app.MapInvoiceAccountEndpoints();
app.MapSellerProfileEndpoints();
app.MapWebhookEndpoints();
app.MapHookAccountEndpoints();
app.MapHub<WebhookHub>("/hubs/webhooks");
app.MapHealthChecks("/health/live", new HealthCheckOptions
{
    Predicate = check => check.Name == "self"
});
app.MapHealthChecks("/health/ready");

app.Run();

public sealed class DatabaseHealthCheck(IServiceProvider serviceProvider) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = serviceProvider.CreateAsyncScope();
            var invoiceDb = scope.ServiceProvider.GetRequiredService<InvoiceDbContext>();
            var hooksDb = scope.ServiceProvider.GetRequiredService<HooksDbContext>();
            if (!await invoiceDb.Database.CanConnectAsync(cancellationToken) ||
                !await hooksDb.Database.CanConnectAsync(cancellationToken))
            {
                return HealthCheckResult.Unhealthy("One or more databases are unavailable.");
            }

            return HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Database health check failed.", exception);
        }
    }
}
