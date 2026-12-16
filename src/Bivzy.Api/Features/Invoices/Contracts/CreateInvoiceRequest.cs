using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Request data for creating an invoice.</summary>
public sealed record CreateInvoiceRequest
{
    [Required, MaxLength(50)]
    public required string InvoiceNumber { get; init; }

    public required DateOnly InvoiceDate { get; init; }

    [Required, MaxLength(200)]
    public required string SellerName { get; init; }

    [MaxLength(15)]
    public string? SellerGstin { get; init; }

    [Required, MaxLength(1000)]
    public required string SellerAddress { get; init; }

    [Required, MaxLength(100)]
    public required string SellerState { get; init; }

    [Required, MaxLength(200)]
    public required string BuyerName { get; init; }

    [MaxLength(15)]
    public string? BuyerGstin { get; init; }

    [Required, MaxLength(1000)]
    public required string BuyerAddress { get; init; }

    [Required, MaxLength(100)]
    public required string BuyerState { get; init; }

    [MaxLength(2000)]
    public string? Notes { get; init; }

    [Required, MinLength(1), MaxLength(200)]
    public required List<CreateInvoiceItemRequest> Items { get; init; }
}

/// <summary>Request data for one invoice line item.</summary>
public sealed record CreateInvoiceItemRequest
{
    [Required, MaxLength(300)]
    public required string Description { get; init; }

    [MaxLength(20)]
    public string? Hsn { get; init; }

    [Range(typeof(decimal), "0.001", "1000000")]
    public decimal Quantity { get; init; }

    [Range(typeof(decimal), "0", "999999999")]
    public decimal Rate { get; init; }

    [Range(typeof(decimal), "0", "100")]
    public decimal GstRate { get; init; }
}
