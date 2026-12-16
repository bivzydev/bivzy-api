using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Services;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Bivzy.Api.Features.Invoices.Endpoints;

public static class InvoiceEndpoints
{
    public static WebApplication MapInvoiceEndpoints(this WebApplication app)
    {
        var invoices = app.MapGroup("/api/invoices")
            .WithTags("Invoices");

        invoices.MapGet("/", async (IInvoiceService service, CancellationToken cancellationToken) =>
                TypedResults.Ok(await service.GetAllAsync(cancellationToken)))
            .WithName("GetInvoices")
            .WithSummary("List invoices")
            .WithDescription("Returns invoices ordered by most recently created.")
            .Produces<IReadOnlyList<InvoiceResponse>>(StatusCodes.Status200OK);

        invoices.MapGet("/{id:guid}", async Task<Results<Ok<InvoiceResponse>, NotFound>> (
                Guid id,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                var invoice = await service.GetByIdAsync(id, cancellationToken);
                return invoice is null ? TypedResults.NotFound() : TypedResults.Ok(invoice);
            })
            .WithName("GetInvoiceById")
            .WithSummary("Get an invoice")
            .WithDescription("Returns a single invoice by its unique identifier.")
            .Produces<InvoiceResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);

        invoices.MapPost("/", async Task<Created<InvoiceResponse>> (
                CreateInvoiceRequest request,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                var invoice = await service.CreateAsync(request, cancellationToken);
                return TypedResults.Created($"/api/invoices/{invoice.Id}", invoice);
            })
            .WithName("CreateInvoice")
            .WithSummary("Create an invoice")
            .WithDescription("Stores an invoice and its line items, then returns calculated tax totals.")
            .Produces<InvoiceResponse>(StatusCodes.Status201Created)
            .ProducesValidationProblem();

        invoices.MapPut("/{id:guid}", async Task<Results<Ok<InvoiceResponse>, NotFound>> (
                Guid id,
                UpdateInvoiceRequest request,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                var invoice = await service.UpdateAsync(id, request, cancellationToken);
                return invoice is null ? TypedResults.NotFound() : TypedResults.Ok(invoice);
            })
            .WithName("UpdateInvoice")
            .WithSummary("Replace an invoice")
            .WithDescription("Replaces an invoice and all of its line items.")
            .Produces<InvoiceResponse>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesValidationProblem();

        invoices.MapDelete("/{id:guid}", async Task<Results<NoContent, NotFound>> (
                Guid id,
                IInvoiceService service,
                CancellationToken cancellationToken) =>
            {
                var deleted = await service.DeleteAsync(id, cancellationToken);
                return deleted ? TypedResults.NoContent() : TypedResults.NotFound();
            })
            .WithName("DeleteInvoice")
            .WithSummary("Delete an invoice")
            .WithDescription("Permanently deletes an invoice and its line items.")
            .Produces(StatusCodes.Status204NoContent)
            .Produces(StatusCodes.Status404NotFound);

        return app;
    }
}
