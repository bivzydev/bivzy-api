using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Webhooks.Data;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Bivzy.Api.Infrastructure;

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
