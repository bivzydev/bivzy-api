using System.Security.Claims;
using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bivzy.Api.Features.Invoices.Endpoints;

public static class InvoiceEndpoints
{
    public static WebApplication MapInvoiceEndpoints(this WebApplication app)
    {
        var invoices = app.MapGroup("/api/invoices")
            .RequireAuthorization(InvoiceCookieAuthenticationHandler.PolicyName)
            .WithTags("Invoices");

        invoices.MapGet("/", async Task<Results<
                Ok<IReadOnlyList<InvoiceSummaryResponse>>,
                UnauthorizedHttpResult>> (
                ClaimsPrincipal principal,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantId(principal, out var tenantId))
                {
                    return TypedResults.Unauthorized();
                }

                return TypedResults.Ok(await service.GetAllAsync(tenantId, cancellationToken));
            })
            .WithName("GetInvoices")
            .WithSummary("List invoices for the current business")
            .WithDescription("Returns the authenticated business's invoices, newest first.")
            .Produces<IReadOnlyList<InvoiceSummaryResponse>>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status401Unauthorized);

        invoices.MapGet("/{id:guid}", async Task<Results<
                Ok<InvoiceResponse>,
                NotFound,
                UnauthorizedHttpResult>> (
                Guid id,
                ClaimsPrincipal principal,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                if (!TryGetTenantId(principal, out var tenantId))
                {
                    return TypedResults.Unauthorized();
                }

                var invoice = await service.GetByIdAsync(tenantId, id, cancellationToken);
                return invoice is null ? TypedResults.NotFound() : TypedResults.Ok(invoice);
            })
            .WithName("GetInvoiceById")
            .WithSummary("Get an invoice")
            .WithDescription("Returns an invoice owned by the authenticated business.")
            .Produces<InvoiceResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status401Unauthorized);

        invoices.MapPost("/", async Task<Results<
                Created<InvoiceResponse>,
                UnauthorizedHttpResult,
                ProblemHttpResult>> (
                CreateInvoiceRequest request,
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

                var invoice = await service.CreateAsync(tenantId, request, cancellationToken);
                return TypedResults.Created($"/api/invoices/{invoice.Id}", invoice);
            })
            .WithName("CreateInvoice")
            .WithSummary("Create an invoice")
            .WithDescription("Stores an invoice and its line items, then calculates tax totals.")
            .Produces<InvoiceResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesValidationProblem();

        invoices.MapPut("/{id:guid}", async Task<Results<
                Ok<InvoiceResponse>,
                NotFound,
                UnauthorizedHttpResult,
                ProblemHttpResult>> (
                Guid id,
                UpdateInvoiceRequest request,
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

                var invoice = await service.UpdateAsync(tenantId, id, request, cancellationToken);
                return invoice is null ? TypedResults.NotFound() : TypedResults.Ok(invoice);
            })
            .WithName("UpdateInvoice")
            .WithSummary("Replace an invoice")
            .WithDescription("Replaces an invoice owned by the authenticated business.")
            .Produces<InvoiceResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized)
            .ProducesValidationProblem();

        invoices.MapDelete("/{id:guid}", async Task<Results<
                NoContent,
                NotFound,
                UnauthorizedHttpResult,
                ProblemHttpResult>> (
                Guid id,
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

                var deleted = await service.DeleteAsync(tenantId, id, cancellationToken);
                return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
            })
            .WithName("DeleteInvoice")
            .WithSummary("Delete an invoice")
            .WithDescription("Deletes an invoice owned by the authenticated business.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound)
            .Produces(StatusCodes.Status400BadRequest)
            .Produces(StatusCodes.Status401Unauthorized);

        return app;
    }

    private static bool TryGetTenantId(ClaimsPrincipal principal, out Guid tenantId) =>
        Guid.TryParse(principal.FindFirstValue(InvoiceCookieAuthenticationHandler.TenantClaimType), out tenantId);
}
