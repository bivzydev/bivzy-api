namespace Bivzy.Api.Features.Invoices.Models;

public sealed class Invoice
{
    public Guid Id { get; set; }

    public Guid TenantId { get; set; }

    public string InvoiceNumber { get; set; } = string.Empty;

    public DateOnly InvoiceDate { get; set; }

    public string SellerName { get; set; } = string.Empty;

    public string? SellerGstin { get; set; }

    public string SellerAddress { get; set; } = string.Empty;

    public string SellerState { get; set; } = string.Empty;

    public string BuyerName { get; set; } = string.Empty;

    public string? BuyerGstin { get; set; }

    public string BuyerAddress { get; set; } = string.Empty;

    public string BuyerState { get; set; } = string.Empty;

    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public List<InvoiceItem> Items { get; set; } = [];
}
