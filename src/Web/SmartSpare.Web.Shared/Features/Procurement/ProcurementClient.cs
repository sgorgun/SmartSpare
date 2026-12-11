using System.Globalization;
using System.Net.Http.Json;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Procurement;

/// <summary>
/// The Procurement API, <c>/api/v1/procurement</c> (STAGE_3_PLAN 8.5: one typed client per module). The supplier catalogue
/// itself goes through the shared <c>CatalogClient</c>; this client holds what hangs off a supplier: contact persons, part
/// suppliers and their prices, and the default lead time (PR 7k3d).
/// </summary>
public class ProcurementClient(HttpClient http) : ApiClientBase(http)
{
    public virtual Task<ApiResult<List<SupplierContactDto>>> ListContactsAsync(int supplierId, CancellationToken cancellationToken = default) =>
        SendAsync<List<SupplierContactDto>>(Get($"api/v1/procurement/suppliers/{supplierId}/contacts"), cancellationToken);

    public virtual Task<ApiResult<SupplierContactDto>> AddContactAsync(int supplierId, SupplierContactWrite request, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierContactDto>(Post($"api/v1/procurement/suppliers/{supplierId}/contacts", request), cancellationToken);

    public virtual Task<ApiResult<SupplierContactDto>> ChangeContactAsync(
        int supplierId, long contactId, SupplierContactWrite request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierContactDto>(WithVersion(new HttpRequestMessage(HttpMethod.Put, Path($"api/v1/procurement/suppliers/{supplierId}/contacts/{contactId}"))
        {
            Content = JsonContent.Create(request),
        }, version), cancellationToken);

    /// <summary>Erases the personal data of a contact (GDPR Art. 17); the row stays for history.</summary>
    public virtual Task<ApiResult<SupplierContactDto>> AnonymiseContactAsync(int supplierId, long contactId, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierContactDto>(Post($"api/v1/procurement/suppliers/{supplierId}/contacts/{contactId}/anonymise", null), cancellationToken);

    /// <summary>The parts a supplier offers: the active ones, or the archived ones.</summary>
    public virtual Task<ApiResult<List<SupplierPartDto>>> ListSupplierPartsAsync(int supplierId, bool archived, CancellationToken cancellationToken = default) =>
        SendAsync<List<SupplierPartDto>>(Get($"api/v1/procurement/suppliers/{supplierId}/parts?archived={(archived ? "true" : "false")}"), cancellationToken);

    public virtual Task<ApiResult<SupplierPartDto>> OfferPartAsync(int supplierId, SupplierPartCreate request, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierPartDto>(Post($"api/v1/procurement/suppliers/{supplierId}/parts", request), cancellationToken);

    public virtual Task<ApiResult<SupplierPartDto>> ChangeSupplierPartAsync(long id, SupplierPartChange request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierPartDto>(WithVersion(new HttpRequestMessage(HttpMethod.Put, Path($"api/v1/procurement/supplier-parts/{id}"))
        {
            Content = JsonContent.Create(request),
        }, version), cancellationToken);

    /// <summary>One of the part supplier actions: <c>primary</c>, <c>archive</c> or <c>restore</c> (If-Match).</summary>
    public virtual Task<ApiResult<SupplierPartDto>> SupplierPartActionAsync(long id, string action, string version, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierPartDto>(WithVersion(new HttpRequestMessage(HttpMethod.Post, Path($"api/v1/procurement/supplier-parts/{id}/{action}")), version), cancellationToken);

    public virtual Task<ApiResult<List<SupplierPriceDto>>> ListPricesAsync(long supplierPartId, CancellationToken cancellationToken = default) =>
        SendAsync<List<SupplierPriceDto>>(Get($"api/v1/procurement/supplier-parts/{supplierPartId}/prices"), cancellationToken);

    public virtual Task<ApiResult<SupplierPriceDto>> AddPriceAsync(long supplierPartId, SupplierPriceCreate request, CancellationToken cancellationToken = default) =>
        SendAsync<SupplierPriceDto>(Post($"api/v1/procurement/supplier-parts/{supplierPartId}/prices", request), cancellationToken);

    /// <summary>Withdraws a price that has not started yet.</summary>
    public virtual Task<ApiResult<NoContent>> WithdrawPriceAsync(long supplierPartId, long priceId, CancellationToken cancellationToken = default) =>
        SendAsync<NoContent>(Post($"api/v1/procurement/supplier-parts/{supplierPartId}/prices/{priceId}/withdraw", null), cancellationToken);

    public virtual Task<ApiResult<LeadTimePolicyDto>> GetLeadTimePolicyAsync(CancellationToken cancellationToken = default) =>
        SendAsync<LeadTimePolicyDto>(Get("api/v1/procurement/lead-time-policy"), cancellationToken);

    public virtual Task<ApiResult<LeadTimePolicyDto>> ChangeLeadTimePolicyAsync(LeadTimePolicyWrite request, string version, CancellationToken cancellationToken = default) =>
        SendAsync<LeadTimePolicyDto>(WithVersion(new HttpRequestMessage(HttpMethod.Put, "api/v1/procurement/lead-time-policy") { Content = JsonContent.Create(request) }, version),
            cancellationToken);

    /// <summary>Purchase orders, newest first (PR 7r1).</summary>
    public virtual Task<ApiResult<PagedResponse<PurchaseOrderSummary>>> ListPurchaseOrdersAsync(
        string? status, int? supplierId, short? warehouseId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = new List<string> { Path($"page={page}"), Path($"pageSize={pageSize}") };
        if (status is not null)
        {
            query.Add("status=" + Uri.EscapeDataString(status));
        }

        if (supplierId is { } supplier)
        {
            query.Add(Path($"supplierId={supplier}"));
        }

        if (warehouseId is { } hub)
        {
            query.Add(Path($"warehouseId={hub}"));
        }

        return SendAsync<PagedResponse<PurchaseOrderSummary>>(Get("api/v1/procurement/purchase-orders?" + string.Join('&', query)), cancellationToken);
    }

    public virtual Task<ApiResult<PurchaseOrderDetails>> GetPurchaseOrderAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync<PurchaseOrderDetails>(Get($"api/v1/procurement/purchase-orders/{id}"), cancellationToken);

    /// <summary>
    /// A step of <c>allowedActions</c> (submit, approve, returnToDraft, export, cancel, refreshPrices) with the version read as
    /// If-Match; return to draft and cancel carry the reason.
    /// </summary>
    public virtual Task<ApiResult<PurchaseOrderDetails>> PurchaseOrderStepAsync(
        long id, string action, string? reason, string version, CancellationToken cancellationToken = default)
    {
        var body = action is PurchaseOrderActions.ReturnToDraft or PurchaseOrderActions.Cancel ? new PurchaseOrderReasonRequest(reason ?? string.Empty) : null;
        return SendAsync<PurchaseOrderDetails>(WithVersion(Post($"api/v1/procurement/purchase-orders/{id}/{StepPath(action)}", body), version), cancellationToken);
    }

    /// <summary>Creates a draft (PR 7r2); the lines may follow.</summary>
    public virtual Task<ApiResult<PurchaseOrderDetails>> CreatePurchaseOrderAsync(CreatePurchaseOrderRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<PurchaseOrderDetails>(Post($"api/v1/procurement/purchase-orders", request), cancellationToken);

    /// <summary>Replaces the lines of a draft (PR 7r2); a part already on the order keeps its price.</summary>
    public virtual Task<ApiResult<PurchaseOrderDetails>> ReplacePurchaseOrderLinesAsync(
        long id, ReplacePurchaseOrderLinesRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<PurchaseOrderDetails>(new HttpRequestMessage(HttpMethod.Put, Path($"api/v1/procurement/purchase-orders/{id}/lines")) { Content = JsonContent.Create(request) },
            cancellationToken);

    /// <summary>The parts a new line of the supplier's orders accepts today: the order editor's part picker.</summary>
    public virtual Task<ApiResult<List<OrderablePart>>> ListOrderablePartsAsync(int supplierId, CancellationToken cancellationToken = default) =>
        SendAsync<List<OrderablePart>>(Get($"api/v1/procurement/suppliers/{supplierId}/orderable-parts"), cancellationToken);

    public virtual Task<ApiResult<List<ApprovalThresholdDto>>> ListApprovalThresholdsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ApprovalThresholdDto>>(Get("api/v1/procurement/approval-thresholds"), cancellationToken);

    /// <summary>Sets a currency's threshold: a new one without a version, a change with the version read (If-Match).</summary>
    public virtual Task<ApiResult<ApprovalThresholdDto>> SetApprovalThresholdAsync(
        string currency, ApprovalThresholdWrite request, string? version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(HttpMethod.Put, "api/v1/procurement/approval-thresholds/" + Uri.EscapeDataString(currency))
        {
            Content = JsonContent.Create(request),
        };
        return SendAsync<ApprovalThresholdDto>(version is null ? message : WithVersion(message, version), cancellationToken);
    }

    public virtual Task<ApiResult<NoContent>> RemoveApprovalThresholdAsync(string currency, string version, CancellationToken cancellationToken = default) =>
        SendAsync<NoContent>(WithVersion(new HttpRequestMessage(HttpMethod.Delete, "api/v1/procurement/approval-thresholds/" + Uri.EscapeDataString(currency)), version),
            cancellationToken);

    /// <summary>Posted goods receipts, newest first (PR 7r3).</summary>
    public virtual Task<ApiResult<PagedResponse<GoodsReceiptSummary>>> ListGoodsReceiptsAsync(
        int? supplierId, short? warehouseId, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = new List<string> { Path($"page={page}"), Path($"pageSize={pageSize}") };
        if (supplierId is { } supplier)
        {
            query.Add(Path($"supplierId={supplier}"));
        }

        if (warehouseId is { } hub)
        {
            query.Add(Path($"warehouseId={hub}"));
        }

        return SendAsync<PagedResponse<GoodsReceiptSummary>>(Get("api/v1/procurement/goods-receipts?" + string.Join('&', query)), cancellationToken);
    }

    public virtual Task<ApiResult<GoodsReceiptDetails>> GetGoodsReceiptAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync<GoodsReceiptDetails>(Get($"api/v1/procurement/goods-receipts/{id}"), cancellationToken);

    /// <summary>The open purchase-order lines a receipt from the supplier at the hub may book, each with its open quantity.</summary>
    public virtual Task<ApiResult<List<ReceivableOrderLine>>> ListReceivableLinesAsync(int supplierId, short warehouseId, CancellationToken cancellationToken = default) =>
        SendAsync<List<ReceivableOrderLine>>(Get($"api/v1/procurement/goods-receipts/receivable-lines?supplierId={supplierId}&warehouseId={warehouseId}"), cancellationToken);

    /// <summary>Posts a goods receipt; it is final once posted (ADR 0031).</summary>
    public virtual Task<ApiResult<GoodsReceiptDetails>> PostGoodsReceiptAsync(PostGoodsReceiptRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<GoodsReceiptDetails>(Post($"api/v1/procurement/goods-receipts", request), cancellationToken);

    /// <summary>The URL segment of a step, from its <c>allowedActions</c> spelling.</summary>
    public static string StepPath(string action) => action switch
    {
        PurchaseOrderActions.Submit => "submit",
        PurchaseOrderActions.Approve => "approve",
        PurchaseOrderActions.ReturnToDraft => "return-to-draft",
        PurchaseOrderActions.Export => "export",
        PurchaseOrderActions.Cancel => "cancel",
        PurchaseOrderActions.RefreshPrices => "refresh-prices",
        _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Not a step with its own endpoint."),
    };

    private static string Path(FormattableString path) => path.ToString(CultureInfo.InvariantCulture);

    private static HttpRequestMessage Get(FormattableString path) => new(HttpMethod.Get, Path(path));

    private static HttpRequestMessage Get(string path) => new(HttpMethod.Get, path);

    private static HttpRequestMessage Post(FormattableString path, object? body) =>
        new(HttpMethod.Post, Path(path)) { Content = body is null ? null : JsonContent.Create(body) };

    private static HttpRequestMessage WithVersion(HttpRequestMessage message, string version)
    {
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return message;
    }
}
