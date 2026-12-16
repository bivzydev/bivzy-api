namespace Bivzy.Api.Features.Invoices.Models;

public sealed class InvoiceItem
{
    public int Id { get; set; }

    public Guid InvoiceId { get; set; }

    public int LineNumber { get; set; }

    public string Description { get; set; } = string.Empty;

    public string? Hsn { get; set; }

    public decimal Quantity { get; set; }

    public decimal Rate { get; set; }

    public decimal GstRate { get; set; }
}
