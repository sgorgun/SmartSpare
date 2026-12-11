using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Reporting;

/// <summary>The Reporting API, <c>/api/v1/reporting</c> (STAGE_9_PLAN 1: the KPI dashboard; 3: the audit ledger).</summary>
public class ReportingClient(HttpClient http) : ApiClientBase(http)
{
    private const string Base = "api/v1/reporting/";

    public virtual Task<ApiResult<KpiDashboard>> GetKpisAsync(CancellationToken cancellationToken = default) =>
        SendAsync<KpiDashboard>(new HttpRequestMessage(HttpMethod.Get, Base + "kpis"), cancellationToken);

    /// <summary>One page of the audit ledger, newest first; an empty filter is left out.</summary>
    public virtual Task<ApiResult<AuditLedgerPage>> GetAuditAsync(AuditLedgerQuery filter, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        var query = new List<string>();
        void Add(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                query.Add(name + "=" + Uri.EscapeDataString(value.Trim()));
            }
        }

        Add("table", filter.Table);
        Add("record", filter.Record);
        Add("actor", filter.Actor);
        Add("action", filter.Action);
        Add("from", filter.From?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Add("to", filter.To?.ToUniversalTime().ToString("O", System.Globalization.CultureInfo.InvariantCulture));
        Add("cursor", filter.Cursor);
        Add("limit", filter.Limit?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var uri = Base + "audit" + (query.Count > 0 ? "?" + string.Join('&', query) : string.Empty);
        return SendAsync<AuditLedgerPage>(new HttpRequestMessage(HttpMethod.Get, uri), cancellationToken);
    }
}
