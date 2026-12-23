using Bivzy.Api.Features.Invoices.Contracts;

namespace Bivzy.Api.Features.Invoices.Services;

public interface IInvoiceService
{
    Task<IReadOnlyList<InvoiceSummaryResponse>> GetAllAsync(
        Guid tenantId,
        CancellationToken cancellationToken);

    Task<InvoiceResponse?> GetByIdAsync(Guid tenantId, Guid id, CancellationToken cancellationToken);

    Task<InvoiceResponse> CreateAsync(
        Guid tenantId,
        CreateInvoiceRequest request,
        CancellationToken cancellationToken);

    Task<InvoiceResponse?> UpdateAsync(
        Guid tenantId,
        Guid id,
        UpdateInvoiceRequest request,
        CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid tenantId, Guid id, CancellationToken cancellationToken);

    Task<SellerProfileResponse?> GetSellerProfileAsync(Guid tenantId, CancellationToken cancellationToken);

    Task<SellerProfileResponse> SaveSellerProfileAsync(
        Guid tenantId,
        SellerProfileRequest request,
        CancellationToken cancellationToken);
}
