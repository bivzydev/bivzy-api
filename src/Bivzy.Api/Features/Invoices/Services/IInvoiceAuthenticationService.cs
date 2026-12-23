using Bivzy.Api.Features.Invoices.Contracts;

namespace Bivzy.Api.Features.Invoices.Services;

public interface IInvoiceAuthenticationService
{
    Task<InvoiceAuthenticationResult?> RegisterAsync(
        RegisterInvoiceAccountRequest request,
        CancellationToken cancellationToken);

    Task<InvoiceAuthenticationResult?> SignInAsync(
        SignInInvoiceAccountRequest request,
        CancellationToken cancellationToken);

    Task<InvoiceAuthenticatedSession?> ValidateSessionAsync(
        string token,
        CancellationToken cancellationToken);

    Task<InvoiceAuthResponse?> GetAuthResponseAsync(
        Guid userId,
        Guid tenantId,
        CancellationToken cancellationToken);

    Task RevokeSessionAsync(Guid sessionId, CancellationToken cancellationToken);
}

public sealed record InvoiceAuthenticationResult(
    string Token,
    DateTimeOffset ExpiresAt,
    InvoiceAuthResponse Response);

public sealed record InvoiceAuthenticatedSession(Guid SessionId, Guid UserId, Guid TenantId);
