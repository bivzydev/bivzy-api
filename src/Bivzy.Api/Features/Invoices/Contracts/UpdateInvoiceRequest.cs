using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Replacement data for an existing invoice.</summary>
public sealed record UpdateInvoiceRequest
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
