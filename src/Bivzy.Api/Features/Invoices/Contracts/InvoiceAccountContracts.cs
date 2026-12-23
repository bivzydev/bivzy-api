using System.ComponentModel.DataAnnotations;

namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Credentials and profile details for creating an invoice account.</summary>
public sealed record RegisterInvoiceAccountRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MinLength(12), MaxLength(100)]
    public required string Password { get; init; }

    [Required, MaxLength(200)]
    public required string DisplayName { get; init; }

    [Required, MaxLength(200)]
    public required string BusinessName { get; init; }
}

/// <summary>Credentials for signing in to an invoice account.</summary>
public sealed record SignInInvoiceAccountRequest
{
    [Required, EmailAddress, MaxLength(256)]
    public required string Email { get; init; }

    [Required, MaxLength(100)]
    public required string Password { get; init; }
}

/// <summary>Business workspace available to the authenticated user.</summary>
public sealed record InvoiceTenantResponse(Guid Id, string Name, string Role);

/// <summary>Authenticated invoice account and its available business workspaces.</summary>
public sealed record InvoiceAuthResponse(
    Guid UserId,
    string DisplayName,
    string Email,
    Guid ActiveTenantId,
    IReadOnlyList<InvoiceTenantResponse> Tenants);

/// <summary>Anti-forgery token returned to browser clients.</summary>
public sealed record CsrfTokenResponse(string RequestToken);
