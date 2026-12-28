using Bivzy.Api.Features.Invoices.Endpoints;
using Bivzy.Api.Features.Webhooks;
using Bivzy.Api.Features.Webhooks.Endpoints;
using Bivzy.Api.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

var infrastructureSettings = builder.AddBivzyInfrastructure();

var app = builder.Build();

app.UseBivzyInfrastructure();
await app.MigrateBivzyDatabasesAsync(infrastructureSettings);

app.MapInvoiceEndpoints();
app.MapInvoiceAccountEndpoints();
app.MapSellerProfileEndpoints();
app.MapWebhookEndpoints();
app.MapHookAccountEndpoints();
app.MapHub<WebhookHub>("/hubs/webhooks");
app.Run();

public partial class Program;
