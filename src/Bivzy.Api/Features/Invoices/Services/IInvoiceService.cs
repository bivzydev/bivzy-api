using Bivzy.Api.Features.Invoices.Contracts;

namespace Bivzy.Api.Features.Invoices.Services;

public interface IInvoiceService
{
    Task<IReadOnlyList<InvoiceResponse>> GetAllAsync(CancellationToken cancellationToken);

    Task<InvoiceResponse?> GetByIdAsync(Guid id, CancellationToken cancellationToken);

    Task<InvoiceResponse> CreateAsync(CreateInvoiceRequest request, CancellationToken cancellationToken);

    Task<InvoiceResponse?> UpdateAsync(Guid id, UpdateInvoiceRequest request, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken);
}
