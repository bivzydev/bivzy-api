namespace Bivzy.Api.Features.Invoices.Models;

public sealed class InvoiceTenantMember
{
    public Guid UserId { get; set; }

    public Guid TenantId { get; set; }

    public string Role { get; set; } = string.Empty;

    public DateTimeOffset JoinedAt { get; set; }
}
