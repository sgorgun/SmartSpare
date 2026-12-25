using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Reporting.Domain.Kpis;
using SmartSpare.Modules.Reporting.Infrastructure.Queries;

namespace SmartSpare.Modules.Reporting.Features.Kpis;

/// <summary><c>GET /api/v1/reporting/kpis</c>, the KPI dashboard (STAGE_9_PLAN 1).</summary>
internal static class KpiEndpoints
{
    private static readonly KpiDashboard Example = new(
    [
        new("KPI-01", "Unit fill rate", "NotMet", KpiSimulations.Of("KPI-01")!.Results[0].Value, "%", 92.0m, "AtLeast",
            "Share of demanded units served from stock in the peak season. The BA defines it for a simulated season, so the figure comes from the inventory simulation, never from this system's data.",
            null, null, [], Qualifier: "Simulated", Simulation: Simulated("KPI-01")),
        new("KPI-02", "Forecast accuracy", "PerClass", null, "% lower RMSSE", 10.0m, "AtLeast",
            "The served forecasting policy's RMSSE against the best of the BA's five statistical benchmarks, on the newest training's validation origins. Judged per demand class only: each class passes the 10 % gate or not, with no overall verdict.",
            new DateTimeOffset(2026, 12, 6, 3, 2, 0, TimeSpan.Zero), 7117,
            [new("INTERMITTENT", -0.4m, false, null), new("LUMPY", 1.5m, false, null)], ClassesPassing: 0, ClassesDecided: 2, Qualifier: "DemoData",
            Simulation: Simulated("KPI-02")),
        new("KPI-03", "Planning lead time", "Met", 0.04m, "minutes", 15.0m, "AtMost",
            "Computing time of the newest succeeded forecast run, named by its date and id: inputs, forecasts, stock levels and recommendations (training excluded). The planner's own work, such as reviewing and deciding the recommendations, is not included.",
            new DateTimeOffset(2026, 12, 7, 5, 0, 3, TimeSpan.Zero), 7219, [], SourceId: 318, Qualifier: "ComputingTimeOnly"),
        new("KPI-04", "Recommendation acceptance", "Met", 83.3m, "%", 80.0m, "AtLeast",
            "Share of decided recommendations accepted without change, all time; the last six months below.",
            new DateTimeOffset(2026, 12, 8, 9, 15, 0, TimeSpan.Zero), 24, [new("2026-12", 83.3m, null, 24)], Qualifier: "DemoData",
            DecisionModes: new KpiDecisionModes(18, 77.8m, 6)),
    ], new DateTimeOffset(2026, 12, 8, 10, 0, 0, TimeSpan.Zero));

    private static KpiSimulation? Simulated(string code) => KpiDashboardQueryHandler.Simulation(KpiSimulations.Of(code));

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapGet("/kpis", async (IQueryHandler<GetKpiDashboardQuery, KpiDashboard> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new GetKpiDashboardQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Reporting.Kpi.View)
            .WithName("GetKpiDashboard")
            .WithSummary("Gets the five business KPIs with their targets and status.")
            .WithDescription("KPI-01 to KPI-05 of the BA (section 2.1), in that order, each with its figure, target, status (Met, NotMet, "
                             + "NoData when there is nothing to measure yet, PerClass when it is judged per demand class), what the figure rests on, the moment it describes and a breakdown per demand "
                             + "class (KPI-02), month (KPI-04) or hub (KPI-05). KPI-01 is defined for a simulated season: its "
                             + "figure is Simulated and never follows the installation's data. KPI-02 has no overall verdict: PerClass, with ClassesPassing of ClassesDecided "
                             + "classes passing the 10 % gate on the served policy. KPI-03 names its forecast run (SourceId, and AsOf its "
                             + "end). Qualifier says what a verdict must be read with: ComputingTimeOnly (KPI-03, the planner's own "
                             + "work is not included), DemoData (KPI-02, KPI-04 and KPI-05, only while the demo dataset is loaded) or Simulated "
                             + "(KPI-01); null otherwise. Simulation holds the fixed results of the inventory simulation (KPI-01, KPI-02 "
                             + "and KPI-05) with their 95 % intervals, apart from the live figures. DecisionModes (KPI-04) shows the individual decisions with their rate and the "
                             + "purchases accepted in batches; the figure counts both. The live figures come from mart.kpi_dashboard(), which checks the permission in the database too (SS301). "
                             + "Permission Reporting.Kpi.View (every planning role).")
            .Produces<KpiDashboard>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, Example);
}
