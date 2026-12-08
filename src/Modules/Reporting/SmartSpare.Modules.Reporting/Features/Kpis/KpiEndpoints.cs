using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Reporting.Infrastructure.Queries;

namespace SmartSpare.Modules.Reporting.Features.Kpis;

/// <summary><c>GET /api/v1/reporting/kpis</c>, the KPI dashboard (STAGE_9_PLAN 1).</summary>
internal static class KpiEndpoints
{
    private static readonly KpiDashboard Example = new(
    [
        new("KPI-01", "Unit fill rate", "NotMeasured", null, "%", 92.0m, "AtLeast",
            "Share of demanded units served from stock in the peak season. It needs the inventory simulation, which was not built, so the system does not measure it.",
            null, null, []),
        new("KPI-02", "Forecast accuracy", "NotMet", 4.6m, "% lower RMSSE", 10.0m, "AtLeast",
            "The served forecasting policy's RMSSE against the best of the BA's five statistical benchmarks, on the newest training's validation origins, per demand class; met when a class passes the 10 % gate.",
            new DateTimeOffset(2026, 12, 6, 3, 2, 0, TimeSpan.Zero), 7117,
            [new("INTERMITTENT", -0.4m, false, null), new("LUMPY", 1.5m, false, null)]),
        new("KPI-04", "Recommendation acceptance", "Met", 83.3m, "%", 80.0m, "AtLeast",
            "Share of decided recommendations accepted without change, all time; the last six months below.",
            new DateTimeOffset(2026, 12, 8, 9, 15, 0, TimeSpan.Zero), 24, [new("2026-12", 83.3m, null, 24)]),
    ], new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapGet("/kpis", async (IQueryHandler<GetKpiDashboardQuery, KpiDashboard> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetKpiDashboardQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Reporting.Kpi.View)
            .WithName("GetKpiDashboard")
            .WithSummary("Gets the five business KPIs with their targets and status.")
            .WithDescription("KPI-01 to KPI-05 of the BA (section 2.1), in that order, each with its figure, target, status (Met, NotMet, "
                             + "NoData when there is nothing to measure yet, NotMeasured when the system cannot measure it), what the figure "
                             + "rests on, the moment it describes and a breakdown per demand class (KPI-02), month (KPI-04) or hub (KPI-05). "
                             + "KPI-01 needs the inventory simulation, which was not built, so it is always NotMeasured. KPI-02 is met when "
                             + "the gate on the served policy passed for a demand class. The figures come from mart.kpi_dashboard(), which "
                             + "checks the permission in the database too (SS301). Permission Reporting.Kpi.View (every planning role).")
            .Produces<KpiDashboard>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, Example);
}
