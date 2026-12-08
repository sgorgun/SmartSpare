using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Web.Client.Http;

namespace SmartSpare.Web.Client.Features.Reporting;

/// <summary>The Reporting API, <c>/api/v1/reporting</c> (STAGE_9_PLAN 1: the KPI dashboard).</summary>
public class ReportingClient(HttpClient http) : ApiClientBase(http)
{
    private const string Base = "api/v1/reporting/";

    public virtual Task<ApiResult<KpiDashboard>> GetKpisAsync(CancellationToken cancellationToken = default) =>
        SendAsync<KpiDashboard>(new HttpRequestMessage(HttpMethod.Get, Base + "kpis"), cancellationToken);
}
