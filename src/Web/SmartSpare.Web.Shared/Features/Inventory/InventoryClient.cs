using System.Globalization;
using System.Net.Http.Json;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Inventory;

/// <summary>The Inventory API, <c>/api/v1/inventory</c> (STAGE_3_PLAN 8.5: one typed client per module).</summary>
public class InventoryClient(HttpClient http) : ApiClientBase(http)
{
    public virtual Task<ApiResult<PagedResponse<PartDto>>> SearchPartsAsync(
        string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"page={page}&pageSize={pageSize}");
        if (!string.IsNullOrWhiteSpace(search))
        {
            query += "&search=" + Uri.EscapeDataString(search.Trim());
        }

        return SendAsync<PagedResponse<PartDto>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/parts?" + query), cancellationToken);
    }

    /// <summary>The part categories of the reference data (PR 7i1b).</summary>
    public virtual Task<ApiResult<List<ReferenceItem>>> ListPartCategoriesAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ReferenceItem>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/part-categories"), cancellationToken);

    /// <summary>The units of measure of the reference data (PR 7i1b).</summary>
    public virtual Task<ApiResult<List<ReferenceItem>>> ListUnitsOfMeasureAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ReferenceItem>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/units-of-measure"), cancellationToken);

    /// <summary>The direct analogues of several parts with their availability at a hub (PR 7i3), in one request.</summary>
    public virtual Task<ApiResult<List<DirectAnalogues>>> ListDirectAnaloguesAsync(
        IReadOnlyCollection<long> partIds, short warehouseId, CancellationToken cancellationToken = default)
    {
        var query = string.Join("&", partIds.Select(id => string.Create(CultureInfo.InvariantCulture, $"partIds={id}")))
            + string.Create(CultureInfo.InvariantCulture, $"&warehouseId={warehouseId}");
        return SendAsync<List<DirectAnalogues>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/direct-analogues?" + query), cancellationToken);
    }

    /// <summary>A part's links, group and supersession chain (ADR 0027).</summary>
    public virtual Task<ApiResult<PartAnaloguesView>> GetPartAnaloguesAsync(long partId, CancellationToken cancellationToken = default) =>
        SendAsync<PartAnaloguesView>(new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/parts/{partId}/analogues")), cancellationToken);

    public virtual Task<ApiResult<PartAnalogueDto>> CreatePartAnalogueAsync(PartAnalogueCreate request, CancellationToken cancellationToken = default) =>
        SendAsync<PartAnalogueDto>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/part-analogues") { Content = System.Net.Http.Json.JsonContent.Create(request) }, cancellationToken);

    /// <summary>Removes a link with the user's reason (ADR 0027 decision 6).</summary>
    public virtual Task<ApiResult<NoContent>> RemovePartAnalogueAsync(long id, string reason, string version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/part-analogues/{id}/remove"))
        {
            Content = System.Net.Http.Json.JsonContent.Create(new RemoveAnalogueRequest(reason)),
        };
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return SendAsync<NoContent>(message, cancellationToken);
    }

    public virtual Task<ApiResult<PartDetails>> GetPartAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync<PartDetails>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/parts/{id}")), cancellationToken);

    // ---- Responsible employees of brands and warehouses (ADR 0026) ---------------------------------------------------

    /// <summary>The active brands by code (the brand catalogue's first page of 100; a dealer has a few dozen brands).</summary>
    public virtual async Task<ApiResult<IReadOnlyList<BrandDto>>> ListBrandsAsync(CancellationToken cancellationToken = default)
    {
        var page = await SendAsync<PagedResponse<BrandDto>>(
            new HttpRequestMessage(HttpMethod.Get, $"api/v1/inventory/brands?pageSize={SmartSpare.ApiContracts.MasterData.CatalogLimits.MaxPageSize}"), cancellationToken).ConfigureAwait(false);
        return page.IsSuccess ? ApiResult.Success<IReadOnlyList<BrandDto>>(page.Value!.Items) : ApiResult.Failure<IReadOnlyList<BrandDto>>(page.Problem!);
    }

    public virtual Task<ApiResult<IReadOnlyList<AssignmentRoleDto>>> ListAssignmentRolesAsync(string kind, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<AssignmentRoleDto>>(
            new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/assignment-roles?kind=" + Uri.EscapeDataString(kind)), cancellationToken);

    /// <summary><paramref name="segment"/> is <c>brands</c> or <c>warehouses</c>.</summary>
    /// <summary>The responsible employees of a record of <paramref name="module"/> (inventory or procurement) under its API segment.</summary>
    public virtual Task<ApiResult<IReadOnlyList<ResponsibleDto>>> GetResponsiblesAsync(string module, string segment, long id, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<ResponsibleDto>>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/{module}/{segment}/{id}/responsibles")), cancellationToken);

    public virtual Task<ApiResult<IReadOnlyList<ResponsibleDto>>> ReplaceResponsiblesAsync(
        string module, string segment, long id, ResponsiblesRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<ResponsibleDto>>(
            new HttpRequestMessage(HttpMethod.Put, string.Create(CultureInfo.InvariantCulture, $"api/v1/{module}/{segment}/{id}/responsibles"))
            {
                Content = JsonContent.Create(request),
            },
            cancellationToken);

    /// <summary>The active warehouses by code (the warehouse catalogue's first page of 100; a dealer has a handful of hubs).</summary>
    public virtual async Task<ApiResult<IReadOnlyList<WarehouseDto>>> ListWarehousesAsync(CancellationToken cancellationToken = default)
    {
        var page = await SendAsync<PagedResponse<WarehouseDto>>(
            new HttpRequestMessage(HttpMethod.Get, $"api/v1/inventory/warehouses?pageSize={SmartSpare.ApiContracts.MasterData.CatalogLimits.MaxPageSize}"), cancellationToken).ConfigureAwait(false);
        return page.IsSuccess ? ApiResult.Success<IReadOnlyList<WarehouseDto>>(page.Value!.Items) : ApiResult.Failure<IReadOnlyList<WarehouseDto>>(page.Problem!);
    }

    public virtual Task<ApiResult<PagedResponse<StockRow>>> GetStockAsync(
        short? warehouseId, string? status, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"page={page}&pageSize={pageSize}");
        if (warehouseId is { } warehouse)
        {
            query += string.Create(CultureInfo.InvariantCulture, $"&warehouseId={warehouse}");
        }

        if (!string.IsNullOrEmpty(status))
        {
            query += "&status=" + Uri.EscapeDataString(status);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            query += "&search=" + Uri.EscapeDataString(search.Trim());
        }

        return SendAsync<PagedResponse<StockRow>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/stock?" + query), cancellationToken);
    }

    public virtual Task<ApiResult<StockPositionDetails>> GetStockPositionAsync(short warehouseId, long partId, CancellationToken cancellationToken = default) =>
        SendAsync<StockPositionDetails>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/stock/{warehouseId}/{partId}")),
            cancellationToken);

    // ---- Transport routes (PR 7j2b) ------------------------------------------------------------------------------------

    /// <summary>The routes leaving and arriving at a warehouse, each with its open transfers.</summary>
    public virtual Task<ApiResult<IReadOnlyList<WarehouseRouteDto>>> ListWarehouseRoutesAsync(short warehouseId, CancellationToken cancellationToken = default) =>
        SendAsync<IReadOnlyList<WarehouseRouteDto>>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/warehouses/{warehouseId}/routes")), cancellationToken);

    public virtual Task<ApiResult<WarehouseRouteDto>> CreateWarehouseRouteAsync(WarehouseRouteCreate request, CancellationToken cancellationToken = default) =>
        SendAsync<WarehouseRouteDto>(new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/warehouse-routes") { Content = JsonContent.Create(request) }, cancellationToken);

    /// <summary>Changes a route against <paramref name="version"/>, the version the user saw (If-Match).</summary>
    public virtual Task<ApiResult<WarehouseRouteDto>> ChangeWarehouseRouteAsync(
        short from, short to, WarehouseRouteChange request, string version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(HttpMethod.Put, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/warehouse-routes/{from}/{to}"))
        {
            Content = JsonContent.Create(request),
        };
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return SendAsync<WarehouseRouteDto>(message, cancellationToken);
    }

    /// <summary>Archives or restores a route against <paramref name="version"/> (If-Match).</summary>
    public virtual Task<ApiResult<WarehouseRouteDto>> SetWarehouseRouteArchivedAsync(
        short from, short to, bool archived, string version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(
            HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/warehouse-routes/{from}/{to}/{(archived ? "archive" : "restore")}"));
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return SendAsync<WarehouseRouteDto>(message, cancellationToken);
    }

    /// <summary>Changes the stock levels against <paramref name="version"/>, the version the user saw (If-Match).</summary>
    public virtual Task<ApiResult<StockRow>> ChangeStockLevelsAsync(
        short warehouseId, long partId, ChangeStockLevelsRequest request, string version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(
            HttpMethod.Put, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/stock/{warehouseId}/{partId}/levels"))
        {
            Content = JsonContent.Create(request),
        };
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return SendAsync<StockRow>(message, cancellationToken);
    }

    /// <summary>"Revert to computed": clears the planner's mark against <paramref name="version"/>, the version the user saw (If-Match).</summary>
    public virtual Task<ApiResult<StockRow>> RevertStockLevelsAsync(
        short warehouseId, long partId, string version, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(
            HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert"));
        message.Headers.TryAddWithoutValidation("If-Match", $"\"{version}\"");
        return SendAsync<StockRow>(message, cancellationToken);
    }

    /// <summary>Active adjustment reasons for the adjustment form; the detail of each entry is its direction (IN, OUT, BOTH).</summary>
    public virtual Task<ApiResult<List<CatalogLookupItem>>> LookupAdjustmentReasonsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<CatalogLookupItem>>(
            new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/adjustment-reasons/lookup?limit=50"), cancellationToken);

    /// <summary>The routes a new transfer may use: active routes between active warehouses (PR 7n2a).</summary>
    public virtual Task<ApiResult<List<TransferRouteOption>>> ListTransferRoutesAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<TransferRouteOption>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/warehouse-routes/lookup"), cancellationToken);

    /// <summary>Records a counter sale at a hub (9e, #479).</summary>
    public virtual Task<ApiResult<CounterSaleResponse>> RecordSaleAsync(CounterSaleRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<CounterSaleResponse>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/sales") { Content = JsonContent.Create(request) }, cancellationToken);

    public virtual Task<ApiResult<StockAdjustmentResponse>> AdjustStockAsync(StockAdjustmentRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<StockAdjustmentResponse>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/stock-adjustments") { Content = JsonContent.Create(request) }, cancellationToken);

    public virtual Task<ApiResult<PagedResponse<TransferSummary>>> ListTransfersAsync(
        string? status, short? warehouseId, string? search, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"page={page}&pageSize={pageSize}");
        if (!string.IsNullOrWhiteSpace(search))
        {
            query += "&search=" + Uri.EscapeDataString(search.Trim());
        }

        if (!string.IsNullOrEmpty(status))
        {
            query += "&status=" + Uri.EscapeDataString(status);
        }

        if (warehouseId is { } warehouse)
        {
            query += string.Create(CultureInfo.InvariantCulture, $"&warehouseId={warehouse}");
        }

        return SendAsync<PagedResponse<TransferSummary>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/transfers?" + query), cancellationToken);
    }

    public virtual Task<ApiResult<TransferDetails>> GetTransferAsync(long id, CancellationToken cancellationToken = default) =>
        SendAsync<TransferDetails>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/transfers/{id}")), cancellationToken);

    public virtual Task<ApiResult<TransferDetails>> CreateTransferAsync(CreateTransferRequest request, CancellationToken cancellationToken = default) =>
        SendAsync<TransferDetails>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/transfers") { Content = JsonContent.Create(request) }, cancellationToken);

    /// <summary>approve, dispatch or receive (no body), or cancel with <paramref name="reason"/>.</summary>
    public virtual Task<ApiResult<TransferDetails>> TransferStepAsync(long id, string action, string? reason = null, CancellationToken cancellationToken = default)
    {
        var message = new HttpRequestMessage(
            HttpMethod.Post, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/transfers/{id}/{action}"));
        if (action == TransferActions.Cancel)
        {
            message.Content = JsonContent.Create(new CancelTransferRequest(reason ?? string.Empty));
        }

        return SendAsync<TransferDetails>(message, cancellationToken);
    }

    /// <summary>Uploads a CSV as multipart form data (source, file).</summary>
    public virtual async Task<ApiResult<ImportBatchDetails>> ImportAsync(string source, string fileName, Stream content, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(content);
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(source), "source");
        var file = new StreamContent(content);
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/csv");
        form.Add(file, "file", fileName);
        return await SendAsync<ImportBatchDetails>(new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/imports") { Content = form }, cancellationToken)
            .ConfigureAwait(false);
    }

    public virtual Task<ApiResult<PagedResponse<ImportBatchResponse>>> ListImportsAsync(int page, int pageSize, CancellationToken cancellationToken = default) =>
        SendAsync<PagedResponse<ImportBatchResponse>>(
            new HttpRequestMessage(HttpMethod.Get, string.Create(CultureInfo.InvariantCulture, $"api/v1/inventory/imports?page={page}&pageSize={pageSize}")),
            cancellationToken);

    /// <summary>The demand lines above mean + 3σ that are not flagged yet (US08, #104).</summary>
    public virtual Task<ApiResult<List<ExceptionalDemandCandidate>>> ListExceptionalDemandCandidatesAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ExceptionalDemandCandidate>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/exceptional-demand/candidates"), cancellationToken);

    /// <summary>The demand lines flagged as exceptional, newest flag first.</summary>
    public virtual Task<ApiResult<List<ExceptionalDemandFlag>>> ListExceptionalDemandFlagsAsync(CancellationToken cancellationToken = default) =>
        SendAsync<List<ExceptionalDemandFlag>>(new HttpRequestMessage(HttpMethod.Get, "api/v1/inventory/exceptional-demand"), cancellationToken);

    /// <summary>Flags a demand line as exceptional with the planner's reason.</summary>
    public virtual Task<ApiResult<NoContent>> FlagExceptionalDemandAsync(ExceptionalDemandChange request, CancellationToken cancellationToken = default) =>
        SendAsync<NoContent>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/exceptional-demand/flag") { Content = JsonContent.Create(request) }, cancellationToken);

    /// <summary>Removes the flag of a demand line with the planner's reason.</summary>
    public virtual Task<ApiResult<NoContent>> UnflagExceptionalDemandAsync(ExceptionalDemandChange request, CancellationToken cancellationToken = default) =>
        SendAsync<NoContent>(
            new HttpRequestMessage(HttpMethod.Post, "api/v1/inventory/exceptional-demand/unflag") { Content = JsonContent.Create(request) }, cancellationToken);
}
