namespace Bivzy.Api.Features.Invoices.Models;

public sealed class SellerProfile
{
    public Guid TenantId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string? Gstin { get; set; }

    public string Address { get; set; } = string.Empty;

    public string State { get; set; } = string.Empty;

    public DateTimeOffset UpdatedAt { get; set; }
}
