using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Reporting;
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
/// </summary>
internal sealed class KpiDashboardQueryHandler(ReportingDbContext db, TimeProvider time) : IQueryHandler<GetKpiDashboardQuery, KpiDashboard>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<KpiDashboard>> Handle(GetKpiDashboardQuery query, CancellationToken cancellationToken)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        var rows = await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var read = await db.Database.SqlQueryRaw<KpiRow>(
                    "SELECT kpi_code, value, as_of, sample_size, breakdown::text AS breakdown, source_id FROM mart.kpi_dashboard()")
                .ToListAsync(ct).ConfigureAwait(false);
            await transaction.RollbackAsync(ct).ConfigureAwait(false);   // a read: nothing to keep
            return read;
        }, cancellationToken).ConfigureAwait(false);
        var figures = rows.Select(r => new KpiFigure(r.KpiCode, r.Value, r.AsOf, r.SampleSize, Parts(r.Breakdown), r.SourceId)).ToList();
        var cards = KpiAssessment.Assess(figures).Select(Card).ToList();
        return new KpiDashboard(cards, time.GetUtcNow());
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
        result.Figure?.SourceId);

    private static List<KpiPart> Parts(string? json) =>
        string.IsNullOrEmpty(json) ? [] : JsonSerializer.Deserialize<List<KpiPart>>(json, Json) ?? [];

    /// <summary>A row of <c>mart.kpi_dashboard()</c>; columns map by snake_case.</summary>
    internal sealed record KpiRow(string KpiCode, decimal? Value, DateTimeOffset? AsOf, long? SampleSize, string? Breakdown, long? SourceId);
}
