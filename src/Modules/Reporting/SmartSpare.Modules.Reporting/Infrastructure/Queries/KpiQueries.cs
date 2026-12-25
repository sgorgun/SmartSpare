using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Infrastructure.Caching;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Reporting.Domain.Kpis;
using SmartSpare.Modules.Reporting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Reporting.Infrastructure.Queries;

/// <summary>The KPI dashboard (STAGE_9_PLAN 1).</summary>
internal sealed record GetKpiDashboardQuery : IQuery<KpiDashboard>;

/// <summary>
/// Reads the KPI figures from <c>mart.kpi_dashboard()</c>, which checks <c>Reporting.Kpi.View</c> in the database too (SS301),
/// and leaves every verdict to <see cref="KpiAssessment"/>. The read runs in a short transaction that is rolled back: the
/// session context (user and permissions) reaches PostgreSQL only at the start of a transaction (SessionContextInterceptor),
/// and without it the function refuses the call (STAGE_9_PLAN 8, finding R1).
/// <para>
/// The figures are cached for <see cref="Expiration"/> (ADR 0036): they are computed over other modules' data (forecast
/// runs and decisions, orders, receipts, stock), and Reporting receives no event when those change, so a short expiration
/// is the only invalidation. The rows are cached, not the dashboard: the verdicts and the time of the dashboard are
/// computed on every request. A cache hit skips the database's own permission check (SS301); the endpoint's policy
/// (<c>Reporting.Kpi.View</c>) still runs on every request, and the figures are the same for every holder.
/// </para>
/// </summary>
internal sealed class KpiDashboardQueryHandler(ReportingDbContext db, TimeProvider time, ReadCache cache) : IQueryHandler<GetKpiDashboardQuery, KpiDashboard>
{
    /// <summary>The tag of the cached figures.</summary>
    public const string CacheTag = "reporting:kpis";

    /// <summary>30 seconds: no event reaches Reporting when the underlying data changes (ADR 0036).</summary>
    public static readonly TimeSpan Expiration = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<KpiDashboard>> Handle(GetKpiDashboardQuery query, CancellationToken cancellationToken)
    {
        var rows = await cache.GetOrCreateAsync("reporting.kpis", "reporting:kpis:rows", ReadAsync, Expiration, [CacheTag], cancellationToken)
            .ConfigureAwait(false);
        var figures = rows.Select(r => new KpiFigure(r.KpiCode, r.Value, r.AsOf, r.SampleSize, Parts(r.Breakdown), r.SourceId)).ToList();
        var cards = KpiAssessment.Assess(figures, rows.Exists(r => r.DemoData)).Select(Card)
            .Select(c => c with { DecisionModes = Modes(rows.Find(r => r.KpiCode == c.Code)) }).ToList();
        return new KpiDashboard(cards, time.GetUtcNow());
    }

    private async ValueTask<List<KpiRow>> ReadAsync(CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var rows = await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var read = await db.Database.SqlQueryRaw<KpiRow>(
                    """
                    SELECT k.kpi_code, k.value, k.as_of, k.sample_size, k.breakdown::text AS breakdown, k.source_id, mart.holds_demo_data() AS demo_data,
                           m.individual_decided, m.individual_acceptance_rate_pct, m.batch_accepted
                    FROM mart.kpi_dashboard() k
                    LEFT JOIN mart.v_kpi_decision_modes m ON k.kpi_code = 'KPI-04'
                    """)
                .ToListAsync(ct).ConfigureAwait(false);
            await transaction.RollbackAsync(ct).ConfigureAwait(false);   // a read: nothing to keep
            return read;
        }, cancellationToken).ConfigureAwait(false);
        return rows;
    }

    private static KpiCard Card(KpiResult result) => new(
        result.Definition.Code,
        result.Definition.Title,
        result.Verdict.ToString(),
        result.Verdict is KpiVerdict.Met or KpiVerdict.NotMet ? result.Figure?.Value : null,
        result.Definition.Unit,
        result.Definition.Target,
        result.Definition.Comparison.ToString(),
        result.Definition.Basis,
        result.Figure?.AsOf,
        result.Figure?.SampleSize,
        (result.Figure?.Breakdown ?? []).Select(p => new KpiBreakdown(p.Label, p.Value, p.Passed, p.Count)).ToList(),
        result.Classes?.Passing,
        result.Classes?.Decided,
        result.Figure?.SourceId,
        result.Qualifier?.ToString(),
        Simulation(result.Simulation));

    /// <summary>The simulated results as the API shows them; the endpoint's example uses the same ones.</summary>
    internal static KpiSimulation? Simulation(SimulatedKpi? simulation) => simulation is null
        ? null
        : new KpiSimulation(
            simulation.Results.Select(r => new KpiSimulatedResult(r.Label, r.Value, r.Lower, r.Upper, r.Unit, r.StockValueMillionEur, r.Verdict?.ToString())).ToList(),
            simulation.Note, simulation.Basis);

    /// <summary>KPI-04's decisions by mode; nothing to show without a decision, or for another KPI.</summary>
    internal static KpiDecisionModes? Modes(KpiRow? row) =>
        row is { IndividualDecided: { } individual, BatchAccepted: { } batch } && individual + batch > 0
            ? new KpiDecisionModes(individual, row.IndividualAcceptanceRatePct, batch)
            : null;

    private static List<KpiPart> Parts(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<KpiPart>>(json, Json) ?? [];

    /// <summary>A row of <c>mart.kpi_dashboard()</c> with <c>mart.holds_demo_data()</c>, the same on every row, and KPI-04's <c>mart.v_kpi_decision_modes</c>; columns map by snake_case.</summary>
    internal sealed record KpiRow(string KpiCode, decimal? Value, DateTimeOffset? AsOf, long? SampleSize, string? Breakdown, long? SourceId, bool DemoData,
        long? IndividualDecided = null, decimal? IndividualAcceptanceRatePct = null, long? BatchAccepted = null);
}
