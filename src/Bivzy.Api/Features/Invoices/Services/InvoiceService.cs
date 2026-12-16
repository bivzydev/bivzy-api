using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Invoices.Services;

public sealed class InvoiceService(InvoiceDbContext dbContext) : IInvoiceService
{
    public async Task<IReadOnlyList<InvoiceResponse>> GetAllAsync(CancellationToken cancellationToken)
    {
        var invoices = await dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Items)
            .ToListAsync(cancellationToken);

        return invoices
            .OrderByDescending(invoice => invoice.CreatedAt)
            .Select(Map)
            .ToArray();
    }

    public async Task<InvoiceResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Include(invoice => invoice.Items)
            .FirstOrDefaultAsync(invoice => invoice.Id == id, cancellationToken);

        return invoice is null ? null : Map(invoice);
    }

    public async Task<InvoiceResponse> CreateAsync(CreateInvoiceRequest request, CancellationToken cancellationToken)
    {
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            CreatedAt = DateTimeOffset.UtcNow
        };
        ApplyRequest(invoice, request);

        dbContext.Invoices.Add(invoice);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Map(invoice);
    }

    public async Task<InvoiceResponse?> UpdateAsync(
        Guid id,
        UpdateInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .Include(existing => existing.Items)
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        dbContext.InvoiceItems.RemoveRange(invoice.Items);
        invoice.Items.Clear();
        ApplyRequest(invoice, request);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(invoice);
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .FirstOrDefaultAsync(existing => existing.Id == id, cancellationToken);

        if (invoice is null)
        {
            return false;
        }

        dbContext.Invoices.Remove(invoice);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static void ApplyRequest(Invoice invoice, CreateInvoiceRequest request)
    {
        ApplyRequest(
            invoice,
            request.InvoiceNumber,
            request.InvoiceDate,
            request.SellerName,
            request.SellerGstin,
            request.SellerAddress,
            request.SellerState,
            request.BuyerName,
            request.BuyerGstin,
            request.BuyerAddress,
            request.BuyerState,
            request.Notes,
            request.Items);
    }

    private static void ApplyRequest(Invoice invoice, UpdateInvoiceRequest request)
    {
        ApplyRequest(
            invoice,
            request.InvoiceNumber,
            request.InvoiceDate,
            request.SellerName,
            request.SellerGstin,
            request.SellerAddress,
            request.SellerState,
            request.BuyerName,
            request.BuyerGstin,
            request.BuyerAddress,
            request.BuyerState,
            request.Notes,
            request.Items);
    }

    private static void ApplyRequest(
        Invoice invoice,
        string invoiceNumber,
        DateOnly invoiceDate,
        string sellerName,
        string? sellerGstin,
        string sellerAddress,
        string sellerState,
        string buyerName,
        string? buyerGstin,
        string buyerAddress,
        string buyerState,
        string? notes,
        List<CreateInvoiceItemRequest> items)
    {
        invoice.InvoiceNumber = invoiceNumber.Trim();
        invoice.InvoiceDate = invoiceDate;
        invoice.SellerName = sellerName.Trim();
        invoice.SellerGstin = NormalizeOptional(sellerGstin);
        invoice.SellerAddress = sellerAddress.Trim();
        invoice.SellerState = sellerState.Trim();
        invoice.BuyerName = buyerName.Trim();
        invoice.BuyerGstin = NormalizeOptional(buyerGstin);
        invoice.BuyerAddress = buyerAddress.Trim();
        invoice.BuyerState = buyerState.Trim();
        invoice.Notes = NormalizeOptional(notes);

        invoice.Items = items
            .Select((item, index) => new InvoiceItem
            {
                LineNumber = index + 1,
                Description = item.Description.Trim(),
                Hsn = NormalizeOptional(item.Hsn),
                Quantity = item.Quantity,
                Rate = item.Rate,
                GstRate = item.GstRate
            })
            .ToList();
    }

    private static InvoiceResponse Map(Invoice invoice)
    {
        var items = invoice.Items
            .OrderBy(item => item.LineNumber)
            .Select(item => new InvoiceItemResponse(
                item.LineNumber,
                item.Description,
                item.Hsn,
                item.Quantity,
                item.Rate,
                item.GstRate,
                item.Quantity * item.Rate))
            .ToArray();
        var subTotal = items.Sum(item => item.Amount);
        var totalGst = invoice.Items.Sum(item => item.Quantity * item.Rate * item.GstRate / 100m);
        var isIntraState = string.Equals(invoice.SellerState, invoice.BuyerState, StringComparison.OrdinalIgnoreCase);
        var cgst = isIntraState ? totalGst / 2m : 0m;
        var sgst = isIntraState ? totalGst / 2m : 0m;
        var igst = isIntraState ? 0m : totalGst;

        return new InvoiceResponse(
            invoice.Id,
            invoice.InvoiceNumber,
            invoice.InvoiceDate,
            invoice.SellerName,
            invoice.SellerGstin,
            invoice.SellerAddress,
            invoice.SellerState,
            invoice.BuyerName,
            invoice.BuyerGstin,
            invoice.BuyerAddress,
            invoice.BuyerState,
            invoice.Notes,
            items,
            subTotal,
            totalGst,
            cgst,
            sgst,
            igst,
            subTotal + totalGst,
            invoice.CreatedAt);
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
