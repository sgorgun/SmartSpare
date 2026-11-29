using System.Globalization;
using System.Net.Http.Json;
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
