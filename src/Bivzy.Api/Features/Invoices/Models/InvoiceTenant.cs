namespace Bivzy.Api.Features.Invoices.Models;

public sealed class InvoiceTenant
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }
}
