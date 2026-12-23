using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Request data for creating an invoice.</summary>
public sealed record CreateInvoiceRequest
{
    [Required, MaxLength(50)]
    public required string InvoiceNumber { get; init; }

    public required DateOnly InvoiceDate { get; init; }

    [Required]
    public required InvoicePartyRequest Seller { get; init; }

    [Required]
    public required InvoicePartyRequest Buyer { get; init; }

    [MaxLength(2000)]
    public string? Notes { get; init; }

    [Required, MinLength(1), MaxLength(200)]
    public required List<CreateInvoiceItemRequest> Items { get; init; }

    public decimal? TotalAmount { get; init; }
}

/// <summary>Seller or buyer details attached to an invoice.</summary>
public sealed record InvoicePartyRequest
{
    [Required, MaxLength(200)]
    public required string Name { get; init; }

    [MaxLength(15)]
    public string? Gstin { get; init; }

    [Required, MaxLength(1000)]
    public required string Address { get; init; }

    [Required, MaxLength(100)]
    public required string State { get; init; }
}

/// <summary>Request data for one invoice line item.</summary>
public sealed record CreateInvoiceItemRequest
{
    [Required, MaxLength(300)]
    public required string Description { get; init; }

    [MaxLength(20)]
    public string? Hsn { get; init; }

    [Range(typeof(decimal), "0.001", "1000000")]
    public decimal Qty { get; init; }

    [Range(typeof(decimal), "0", "999999999")]
    public decimal Rate { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public decimal GstRate { get; init; }
}
