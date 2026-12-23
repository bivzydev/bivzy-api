namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Invoice data returned by the API, including server-calculated totals.</summary>
public sealed record InvoiceResponse(
    Guid Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    InvoicePartyResponse Seller,
    InvoicePartyResponse Buyer,
    string? Notes,
    IReadOnlyList<InvoiceItemResponse> Items,
    decimal SubTotal,
    decimal TotalGst,
    decimal Cgst,
    decimal Sgst,
    decimal Igst,
    decimal TotalAmount,
    DateTimeOffset CreatedAt);

/// <summary>Seller or buyer details returned with an invoice.</summary>
public sealed record InvoicePartyResponse(
    string Name,
    string? Gstin,
    string Address,
    string State);

/// <summary>Compact invoice data returned by the history endpoint.</summary>
public sealed record InvoiceSummaryResponse(
    Guid Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    decimal TotalAmount,
    DateTimeOffset CreatedAt);

/// <summary>An invoice line item returned by the API.</summary>
public sealed record InvoiceItemResponse(
    int LineNumber,
    string Description,
    string? Hsn,
    decimal Qty,
    decimal Rate,
    decimal GstRate,
    decimal Amount);
