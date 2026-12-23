using Bivzy.Api.Features.Invoices.Contracts;
using Bivzy.Api.Features.Invoices.Data;
using Bivzy.Api.Features.Invoices.Models;
using Microsoft.EntityFrameworkCore;

namespace Bivzy.Api.Features.Invoices.Services;

public sealed class InvoiceService(InvoiceDbContext dbContext, TimeProvider timeProvider) : IInvoiceService
{
    public async Task<IReadOnlyList<InvoiceSummaryResponse>> GetAllAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        var invoices = await dbContext.Invoices
            .AsNoTracking()
            .Where(invoice => invoice.TenantId == tenantId)
            .Include(invoice => invoice.Items)
            .ToListAsync(cancellationToken);

        return invoices
            .OrderByDescending(invoice => invoice.CreatedAt)
            .Select(invoice =>
            {
                var response = Map(invoice);
                return new InvoiceSummaryResponse(
                    response.Id,
                    response.InvoiceNumber,
                    response.InvoiceDate,
                    response.TotalAmount,
                    response.CreatedAt);
            })
            .ToArray();
    }

    public async Task<InvoiceResponse?> GetByIdAsync(
        Guid tenantId,
        Guid id,
        CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .AsNoTracking()
            .Where(item => item.TenantId == tenantId)
            .Include(item => item.Items)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        return invoice is null ? null : Map(invoice);
    }

    public async Task<InvoiceResponse> CreateAsync(
        Guid tenantId,
        CreateInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var invoice = new Invoice
        {
            Id = Guid.NewGuid(),
            TenantId = tenantId,
            CreatedAt = timeProvider.GetUtcNow()
        };
        ApplyRequest(invoice, request);
        await ApplySellerProfileAsync(tenantId, request.Seller, timeProvider.GetUtcNow(), cancellationToken);

        dbContext.Invoices.Add(invoice);
        await dbContext.SaveChangesAsync(cancellationToken);

        return Map(invoice);
    }

    public async Task<InvoiceResponse?> UpdateAsync(
        Guid tenantId,
        Guid id,
        UpdateInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .Where(item => item.TenantId == tenantId)
            .Include(item => item.Items)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (invoice is null)
        {
            return null;
        }

        dbContext.InvoiceItems.RemoveRange(invoice.Items);
        invoice.Items.Clear();
        ApplyRequest(invoice, request);
        await ApplySellerProfileAsync(tenantId, request.Seller, timeProvider.GetUtcNow(), cancellationToken);

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(invoice);
    }

    public async Task<bool> DeleteAsync(Guid tenantId, Guid id, CancellationToken cancellationToken)
    {
        var invoice = await dbContext.Invoices
            .Where(item => item.TenantId == tenantId)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (invoice is null)
        {
            return false;
        }

        dbContext.Invoices.Remove(invoice);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<SellerProfileResponse?> GetSellerProfileAsync(
        Guid tenantId,
        CancellationToken cancellationToken)
    {
        return await dbContext.SellerProfiles
            .AsNoTracking()
            .Where(profile => profile.TenantId == tenantId)
            .Select(profile => new SellerProfileResponse(
                profile.Name,
                profile.Gstin,
                profile.Address,
                profile.State))
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<SellerProfileResponse> SaveSellerProfileAsync(
        Guid tenantId,
        SellerProfileRequest request,
        CancellationToken cancellationToken)
    {
        await ApplySellerProfileAsync(tenantId, request, timeProvider.GetUtcNow(), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SellerProfileResponse(
            request.Name.Trim(),
            NormalizeOptional(request.Gstin),
            request.Address.Trim(),
            request.State.Trim());
    }

    private async Task ApplySellerProfileAsync(
        Guid tenantId,
        InvoicePartyRequest request,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken)
    {
        var profile = await dbContext.SellerProfiles
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken);
        if (profile is null)
        {
            profile = new SellerProfile { TenantId = tenantId };
            dbContext.SellerProfiles.Add(profile);
        }

        ApplySellerProfile(profile, request.Name, request.Gstin, request.Address, request.State, updatedAt);
    }

    private async Task ApplySellerProfileAsync(
        Guid tenantId,
        SellerProfileRequest request,
        DateTimeOffset updatedAt,
        CancellationToken cancellationToken)
    {
        var profile = await dbContext.SellerProfiles
            .SingleOrDefaultAsync(item => item.TenantId == tenantId, cancellationToken);
        if (profile is null)
        {
            profile = new SellerProfile { TenantId = tenantId };
            dbContext.SellerProfiles.Add(profile);
        }

        ApplySellerProfile(profile, request.Name, request.Gstin, request.Address, request.State, updatedAt);
    }

    private static void ApplySellerProfile(
        SellerProfile profile,
        string name,
        string? gstin,
        string address,
        string state,
        DateTimeOffset updatedAt)
    {
        profile.Name = name.Trim();
        profile.Gstin = NormalizeOptional(gstin);
        profile.Address = address.Trim();
        profile.State = state.Trim();
        profile.UpdatedAt = updatedAt;
    }

    private static void ApplyRequest(Invoice invoice, CreateInvoiceRequest request) =>
        ApplyRequest(
            invoice,
            request.InvoiceNumber,
            request.InvoiceDate,
            request.Seller,
            request.Buyer,
            request.Notes,
            request.Items);

    private static void ApplyRequest(Invoice invoice, UpdateInvoiceRequest request) =>
        ApplyRequest(
            invoice,
            request.InvoiceNumber,
            request.InvoiceDate,
            request.Seller,
            request.Buyer,
            request.Notes,
            request.Items);

    private static void ApplyRequest(
        Invoice invoice,
        string invoiceNumber,
        DateOnly invoiceDate,
        InvoicePartyRequest seller,
        InvoicePartyRequest buyer,
        string? notes,
        List<CreateInvoiceItemRequest> items)
    {
        invoice.InvoiceNumber = invoiceNumber.Trim();
        invoice.InvoiceDate = invoiceDate;
        invoice.SellerName = seller.Name.Trim();
        invoice.SellerGstin = NormalizeOptional(seller.Gstin);
        invoice.SellerAddress = seller.Address.Trim();
        invoice.SellerState = seller.State.Trim();
        invoice.BuyerName = buyer.Name.Trim();
        invoice.BuyerGstin = NormalizeOptional(buyer.Gstin);
        invoice.BuyerAddress = buyer.Address.Trim();
        invoice.BuyerState = buyer.State.Trim();
        invoice.Notes = NormalizeOptional(notes);
        invoice.Items = items
            .Select((item, index) => new InvoiceItem
            {
                LineNumber = index + 1,
                Description = item.Description.Trim(),
                Hsn = NormalizeOptional(item.Hsn),
                Quantity = item.Qty,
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
            new InvoicePartyResponse(
                invoice.SellerName,
                invoice.SellerGstin,
                invoice.SellerAddress,
                invoice.SellerState),
            new InvoicePartyResponse(
                invoice.BuyerName,
                invoice.BuyerGstin,
                invoice.BuyerAddress,
                invoice.BuyerState),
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
