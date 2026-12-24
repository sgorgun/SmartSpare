using SmartSpare.Modules.Forecasting.Domain.LeadTimes;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;

namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// One series as a forecast run serves it: its weekly base forecast over the horizon from the served method (each series'
/// choice where its class passed the gate on the served policy, else its fallback baseline, ADR 0034 amendment 6), with the σ
/// and error quantiles the training stored for that serving policy.
/// </summary>
internal sealed record ServedSeries(
    short WarehouseId,
    long GroupId,
    DemandClass Class,
    ForecastMethodKind Method,
    bool Pooled,
    IReadOnlyList<double> BaseForecast,
    double Sigma,
    IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles);

/// <summary>A part of a hub for a run: its share of its series (1 for an unpooled part), its maintenance, lead time and levels.</summary>
internal sealed record PartInputs(
    long PartId,
    double Share,
    IReadOnlyList<double> Maintenance,
    double LeadTimeWeeks,
    string LeadTimeSource,
    double? PlannerSafetyStock);

/// <summary>One week of one part's forecast: base, maintenance, total and the 80 % interval of the total.</summary>
internal sealed record PartWeek(long PartId, int Week, double Base, double Maintenance, double Total, double Lower, double Upper);

/// <summary>One part's plan of a run (forecast.series_plan): what served it and the NFR08 figures.</summary>
internal sealed record PartPlan(
    long PartId, long? GroupId, bool Pooled, ForecastMethodKind? Method, DemandClass? Class, double Sigma, double LeadTimeWeeks,
    string LeadTimeSource, PlanFigures Figures)
{
    /// <summary>The NFR08 drivers of the plan in the stored precision, as the recommendations read them.</summary>
    public Drivers Drivers => Drivers.Of(Figures.BaseOverReview, Figures.MaintenanceOverCover, Figures.LeadTimeBuffer, Figures.SafetyStock);
}

/// <summary>A part's forecast and plan.</summary>
internal sealed record PlannedPart(IReadOnlyList<PartWeek> Weeks, PartPlan Plan);

/// <summary>One series of a run with its forecast as served and its parts with their shares.</summary>
internal sealed record RunSeries(
    short WarehouseId, long GroupId, DemandClass Class, ForecastMethodKind Method, IReadOnlyList<double> BaseForecast, double Sigma,
    IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles, IReadOnlyList<(long PartId, double Share)> Members);

/// <summary>What a run plans with besides the forecasts: maintenance per run week, the planners' levels, lead times and the policy.</summary>
internal sealed record RunPlanningInputs(
    IReadOnlyDictionary<(short WarehouseId, long PartId), double[]> Maintenance,
    IReadOnlyDictionary<(short WarehouseId, long PartId), double> PlannerLevels,
    IReadOnlyDictionary<long, LeadTime> LeadTimes, int Horizon, double ServiceLevel, double ReviewWeeks)
{
    public PartInputs For(short warehouseId, long partId, double share)
    {
        var lead = LeadTimes.GetValueOrDefault(partId);
        return new PartInputs(partId, share, Maintenance.GetValueOrDefault((warehouseId, partId)) ?? new double[Horizon],
            lead is null ? 0 : lead.Days / 7.0, SourceOf(lead), PlannerLevels.TryGetValue((warehouseId, partId), out var level) ? level : null);
    }

    /// <summary>Where a lead time came from, as series_plan stores it.</summary>
    private static string SourceOf(LeadTime? lead)
    {
        if (lead is null)
        {
            return "none";
        }

        return lead.Source == LeadTimeSource.PrimarySupplier ? "supplier" : "default";
    }
}

/// <summary>
/// The forecast run's arithmetic per hub (STAGE_8_PLAN 5.1-5.2), pure:
/// <list type="bullet">
/// <item>a pooled series' base forecast, interval and σ are split to its parts by their 52-week share (ADR 0027); σ scales
/// with the share, which assumes the parts' errors move together (a stated simplification of the split);</item>
/// <item>maintenance is deterministic: it is added to the total and to both interval bounds, never to the width;</item>
/// <item>safety stock and the reorder point come from <see cref="StockPolicy"/> with the planning policy, the part's lead time
/// and a planner's level where one is set;</item>
/// <item>a part with maintenance demand but no demand history has a zero base, σ 0 and no method.</item>
/// </list>
/// </summary>
internal static class RunPlanner
{
    /// <summary>
    /// Plans a whole run: every part of every series, in the order given, then the parts that have maintenance demand and no series
    /// at their hub, on their maintenance alone.
    /// </summary>
    public static List<(short WarehouseId, PlannedPart Part)> PlanRun(IEnumerable<RunSeries> series, RunPlanningInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(inputs);
        var planned = new List<(short WarehouseId, PlannedPart Part)>();
        var covered = new HashSet<(short, long)>();
        foreach (var s in series)
        {
            var pooled = s.Members.Count > 1 || s.Members.Any(m => m.PartId != s.GroupId);
            var served = new ServedSeries(s.WarehouseId, s.GroupId, s.Class, s.Method, pooled, s.BaseForecast, s.Sigma, s.Quantiles);
            var parts = s.Members.Select(m => inputs.For(s.WarehouseId, m.PartId, m.Share)).ToList();
            foreach (var part in Plan(served, parts, inputs.ServiceLevel, inputs.ReviewWeeks))
            {
                planned.Add((s.WarehouseId, part));
                covered.Add((s.WarehouseId, part.Plan.PartId));
            }
        }

        foreach (var (warehouseId, partId) in inputs.Maintenance.Keys.Where(k => !covered.Contains((k.WarehouseId, k.PartId))))
        {
            planned.Add((warehouseId, MaintenanceOnly(inputs.For(warehouseId, partId, 1), inputs.Horizon, inputs.ServiceLevel, inputs.ReviewWeeks)));
        }

        return planned;
    }

    public static IReadOnlyList<PlannedPart> Plan(ServedSeries series, IReadOnlyList<PartInputs> parts, double serviceLevel, double reviewWeeks)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(parts);
        var interval = ForecastUncertainty.Interval(series.BaseForecast, series.Class, series.Quantiles);
        var planned = new List<PlannedPart>(parts.Count);
        foreach (var part in parts)
        {
            var weeks = new List<PartWeek>(interval.Length);
            var weeklyBase = new double[interval.Length];
            for (var w = 0; w < interval.Length; w++)
            {
                var maintenance = w < part.Maintenance.Count ? part.Maintenance[w] : 0;
                var baseQty = interval[w].Forecast * part.Share;
                weeklyBase[w] = baseQty;
                weeks.Add(new PartWeek(part.PartId, w, baseQty, maintenance, baseQty + maintenance,
                    (interval[w].Lower * part.Share) + maintenance, (interval[w].Upper * part.Share) + maintenance));
            }

            var sigma = series.Sigma * part.Share;
            var figures = StockPolicy.Plan(new PlanInputs(weeklyBase, Pad(part.Maintenance, interval.Length), sigma, part.LeadTimeWeeks, reviewWeeks,
                serviceLevel, part.PlannerSafetyStock));
            planned.Add(new PlannedPart(weeks, new PartPlan(part.PartId, series.GroupId, series.Pooled, series.Method, series.Class, sigma,
                part.LeadTimeWeeks, part.LeadTimeSource, figures)));
        }

        return planned;
    }

    /// <summary>A part with maintenance demand and no demand history: base zero, the maintenance as the whole forecast.</summary>
    public static PlannedPart MaintenanceOnly(PartInputs part, int horizon, double serviceLevel, double reviewWeeks)
    {
        ArgumentNullException.ThrowIfNull(part);
        var maintenance = Pad(part.Maintenance, horizon);
        var weeks = maintenance.Select((m, w) => new PartWeek(part.PartId, w, 0, m, m, m, m)).ToList();
        var figures = StockPolicy.Plan(new PlanInputs(new double[horizon], maintenance, 0, part.LeadTimeWeeks, reviewWeeks, serviceLevel, part.PlannerSafetyStock));
        return new PlannedPart(weeks, new PartPlan(part.PartId, null, false, null, null, 0, part.LeadTimeWeeks, part.LeadTimeSource, figures));
    }

    private static double[] Pad(IReadOnlyList<double> values, int length)
    {
        var padded = new double[length];
        for (var i = 0; i < length && i < values.Count; i++)
        {
            padded[i] = values[i];
        }

        return padded;
    }
}
