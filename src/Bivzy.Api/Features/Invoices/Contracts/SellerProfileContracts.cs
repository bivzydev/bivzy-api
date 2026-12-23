using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Seller business details to save for the current workspace.</summary>
public sealed record SellerProfileRequest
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

/// <summary>Saved seller business details for the current workspace.</summary>
public sealed record SellerProfileResponse(
    string Name,
    string? Gstin,
    string Address,
    string State);
