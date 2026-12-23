using System.Security.Claims;
using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bivzy.Api.Features.Invoices.Endpoints;

public static class InvoiceAccountEndpoints
{
    public static WebApplication MapInvoiceAccountEndpoints(this WebApplication app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Invoice Accounts");

        auth.MapGet("/csrf", (HttpContext context) =>
                TypedResults.Ok(new CsrfTokenResponse(InvoiceCsrfProtection.IssueToken(context))))
            .AllowAnonymous()
            .WithName("GetInvoiceCsrfToken")
            .WithSummary("Issue a browser anti-forgery token")
            .Produces<CsrfTokenResponse>();

        auth.MapPost("/register", async Task<Results<
                Created<InvoiceAuthResponse>,
                Conflict<string>,
                ProblemHttpResult>> (
                RegisterInvoiceAccountRequest request,
                HttpContext context,
                IInvoiceAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                if (!InvoiceCsrfProtection.IsValidRequest(context))
                {
                    return TypedResults.Problem(
                        title: "Invalid anti-forgery token",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                var session = await service.RegisterAsync(request, cancellationToken);
                if (session is null)
                {
                    return TypedResults.Conflict("An account with this email already exists.");
                }

                InvoiceCsrfProtection.SetSessionCookie(context, session);
                return TypedResults.Created("/api/auth/me", session.Response);
            })
            .AllowAnonymous()
            .WithName("RegisterInvoiceAccount")
            .WithSummary("Create an invoice account and business workspace")
            .ProducesValidationProblem();

        auth.MapPost("/login", async Task<Results<
                Ok<InvoiceAuthResponse>,
                UnauthorizedHttpResult,
                ProblemHttpResult>> (
                SignInInvoiceAccountRequest request,
                HttpContext context,
                IInvoiceAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                if (!InvoiceCsrfProtection.IsValidRequest(context))
                {
                    return TypedResults.Problem(
                        title: "Invalid anti-forgery token",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                var session = await service.SignInAsync(request, cancellationToken);
                if (session is null)
                {
                    return TypedResults.Unauthorized();
                }

                InvoiceCsrfProtection.SetSessionCookie(context, session);
                return TypedResults.Ok(session.Response);
            })
            .AllowAnonymous()
            .WithName("SignInInvoiceAccount")
            .WithSummary("Sign in to an invoice account")
            .ProducesValidationProblem();

        auth.MapGet("/me", async Task<Results<Ok<InvoiceAuthResponse>, UnauthorizedHttpResult>> (
                ClaimsPrincipal principal,
                IInvoiceAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetIdentity(principal, out var userId, out var tenantId))
                {
                    return TypedResults.Unauthorized();
                }

                var response = await service.GetAuthResponseAsync(userId, tenantId, cancellationToken);
                return response is null
                    ? TypedResults.Unauthorized()
                    : TypedResults.Ok(response);
            })
            .RequireAuthorization(InvoiceCookieAuthenticationHandler.PolicyName)
            .WithName("GetInvoiceAccount")
            .WithSummary("Get the authenticated invoice account");

        auth.MapPost("/logout", async Task<Results<NoContent, ProblemHttpResult>> (
                ClaimsPrincipal principal,
                HttpContext context,
                IInvoiceAuthenticationService service,
                CancellationToken cancellationToken) =>
            {
                if (!InvoiceCsrfProtection.IsValidRequest(context))
                {
                    return TypedResults.Problem(
                        title: "Invalid anti-forgery token",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                if (Guid.TryParse(principal.FindFirstValue("invoice_session_id"), out var sessionId))
                {
                    await service.RevokeSessionAsync(sessionId, cancellationToken);
                }

                InvoiceCsrfProtection.ClearSessionCookie(context);
                return TypedResults.NoContent();
            })
            .RequireAuthorization(InvoiceCookieAuthenticationHandler.PolicyName)
            .WithName("SignOutInvoiceAccount")
            .WithSummary("Revoke the current invoice account session");

        return app;
    }

    private static bool TryGetIdentity(ClaimsPrincipal principal, out Guid userId, out Guid tenantId)
    {
        var hasUser = Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
        var hasTenant = Guid.TryParse(
            principal.FindFirstValue(InvoiceCookieAuthenticationHandler.TenantClaimType),
            out tenantId);
        return hasUser && hasTenant;
    }
}
