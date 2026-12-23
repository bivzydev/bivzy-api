using System.Security.Claims;
using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bivzy.Api.Features.Invoices.Endpoints;

public static class SellerProfileEndpoints
{
    public static WebApplication MapSellerProfileEndpoints(this WebApplication app)
    {
        var profiles = app.MapGroup("/api/seller-profile")
            .RequireAuthorization(InvoiceCookieAuthenticationHandler.PolicyName)
            .WithTags("Seller Profile");

        profiles.MapGet("/", async Task<Results<Ok<SellerProfileResponse>, NotFound, UnauthorizedHttpResult>> (
                ClaimsPrincipal principal,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantId(principal, out var tenantId))
                {
                    return TypedResults.Unauthorized();
                }

                var profile = await service.GetSellerProfileAsync(tenantId, cancellationToken);
                return profile is null ? TypedResults.NotFound() : TypedResults.Ok(profile);
            })
            .WithName("GetSellerProfile")
            .WithSummary("Get the current business profile")
            .Produces<SellerProfileResponse>()
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized);

        profiles.MapPost("/", async Task<Results<
                Ok<SellerProfileResponse>,
                UnauthorizedHttpResult,
                ProblemHttpResult>> (
                SellerProfileRequest request,
                ClaimsPrincipal principal,
                HttpContext context,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantId(principal, out var tenantId))
                {
                    return TypedResults.Unauthorized();
                }

                if (!InvoiceCsrfProtection.IsValidRequest(context))
                {
                    return TypedResults.Problem(
                        title: "Invalid anti-forgery token",
                        statusCode: StatusCodes.Status400BadRequest);
                }

                var profile = await service.SaveSellerProfileAsync(tenantId, request, cancellationToken);
                return TypedResults.Ok(profile);
            })
            .WithName("SaveSellerProfile")
            .WithSummary("Create or update the current business profile")
            .Produces<SellerProfileResponse>()
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesValidationProblem();

        return app;
    }

    private static bool TryGetTenantId(ClaimsPrincipal principal, out Guid tenantId) =>
        Guid.TryParse(principal.FindFirstValue(InvoiceCookieAuthenticationHandler.TenantClaimType), out tenantId);
}
