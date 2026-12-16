using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Replacement data for an existing invoice.</summary>
public sealed record UpdateInvoiceRequest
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
