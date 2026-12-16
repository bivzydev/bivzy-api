namespace Bivzy.Api.Features.Invoices.Contracts;

/// <summary>Invoice data returned by the API, including calculated tax totals.</summary>
public sealed record InvoiceResponse(
    Guid Id,
    string InvoiceNumber,
    DateOnly InvoiceDate,
    string SellerName,
    string? SellerGstin,
    string SellerAddress,
    string SellerState,
    string BuyerName,
    string? BuyerGstin,
    string BuyerAddress,
    string BuyerState,
    string? Notes,
    IReadOnlyList<InvoiceItemResponse> Items,
    decimal SubTotal,
    decimal TotalGst,
    decimal Cgst,
    decimal Sgst,
    decimal Igst,
    decimal GrandTotal,
    DateTimeOffset CreatedAt);

/// <summary>An invoice line item returned by the API.</summary>
public sealed record InvoiceItemResponse(
    int LineNumber,
    string Description,
    string? Hsn,
    decimal Quantity,
    decimal Rate,
    decimal GstRate,
    decimal Amount);
