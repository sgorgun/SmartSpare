namespace SmartSpare.Modules.Reporting.Domain.Kpis;

/// <summary>Whether a KPI's figure must reach its target or stay at or below it.</summary>
internal enum KpiComparison
{
    AtLeast,
    AtMost,
}

/// <summary>The verdict on a KPI.</summary>
internal enum KpiVerdict
{
    Met,
    NotMet,

    /// <summary>The system measures it, but there is nothing to measure yet (no training, run, decision or stock).</summary>
    NoData,

    /// <summary>The system cannot measure it (KPI-01 needs the inventory simulation, which was not built).</summary>
    NotMeasured,

    /// <summary>
    /// Judged per demand class only, with no overall verdict (KPI-02, the owner's decision P2): the card says how many classes
    /// pass the gate.
    /// </summary>
    PerClass,
}

/// <summary>One of the BA's KPIs (section 2.1): code, name, unit, target and what its figure is.</summary>
internal sealed record KpiDefinition(string Code, string Title, string Unit, decimal Target, KpiComparison Comparison, string Basis);

/// <summary>One part of a KPI's figure: a demand class, a month or a hub.</summary>
internal sealed record KpiPart(string Label, decimal? Value, bool? Passed, long? Count);

/// <summary>
/// A KPI's figure as the database computed it (<c>mart.kpi_dashboard()</c>); <paramref name="SourceId"/> is the record the
/// figure comes from (KPI-03: the forecast run).
/// </summary>
internal sealed record KpiFigure(
    string Code, decimal? Value, DateTimeOffset? AsOf, long? SampleSize, IReadOnlyList<KpiPart> Breakdown, long? SourceId = null);

/// <summary>A KPI with its figure, the verdict and, for a per-class verdict, how many classes pass.</summary>
internal sealed record KpiResult(KpiDefinition Definition, KpiVerdict Verdict, KpiFigure? Figure, ClassTally? Classes = null);

/// <summary>KPI-02: how many of the decided demand classes pass the 10 % gate.</summary>
internal sealed record ClassTally(int Passing, int Decided);

/// <summary>
/// The verdicts of the KPI dashboard (STAGE_9_PLAN 1). The database computes the figures; this decides, per KPI, whether
/// the target is met. KPI-02 has no overall verdict (the owner's decision P2, 8 December 2026): it is shown per demand class
/// as "N of M classes pass the 10 % gate". The gate compares the unrounded RMSSEs, so the passed flags count, never the
/// rounded improvement shown.
/// </summary>
internal static class KpiAssessment
{
    public const string FillRate = "KPI-01";
    public const string ForecastAccuracy = "KPI-02";
    public const string PlanningLeadTime = "KPI-03";
    public const string Acceptance = "KPI-04";
    public const string NonMovingStock = "KPI-05";

    /// <summary>The five KPIs in the BA's order.</summary>
    public static IReadOnlyList<KpiDefinition> Definitions { get; } = new List<KpiDefinition>
    {
        new(FillRate, "Unit fill rate", "%", 92.0m, KpiComparison.AtLeast,
            "Share of demanded units served from stock in the peak season. It needs the inventory simulation, which was not built, so the system does not measure it."),
        new(ForecastAccuracy, "Forecast accuracy", "% lower RMSSE", 10.0m, KpiComparison.AtLeast,
            "The served forecasting policy's RMSSE against the best of the BA's five statistical benchmarks, on the newest training's validation origins. Judged per demand class only: each class passes the 10 % gate or not, with no overall verdict."),
        new(PlanningLeadTime, "Planning lead time", "minutes", 15.0m, KpiComparison.AtMost,
            "Total time of the newest succeeded forecast run, named by its date and id: inputs, forecasts, stock levels and recommendations (training excluded)."),
        new(Acceptance, "Recommendation acceptance", "%", 80.0m, KpiComparison.AtLeast,
            "Share of decided recommendations accepted without change, all time; the last six months below."),
        new(NonMovingStock, "Non-moving stock", "% of stock value", 10.0m, KpiComparison.AtMost,
            "Value share of stock with no demand in the last 12 months, for the network; each hub below."),
    };

    /// <summary>Every KPI in order, with its verdict; a KPI without a figure is NoData, KPI-01 is NotMeasured.</summary>
    public static IReadOnlyList<KpiResult> Assess(IReadOnlyCollection<KpiFigure> figures)
    {
        ArgumentNullException.ThrowIfNull(figures);
        var results = new List<KpiResult>();
        foreach (var definition in Definitions)
        {
            var figure = figures.FirstOrDefault(f => f.Code == definition.Code);
            var verdict = Verdict(definition, figure);
            results.Add(new KpiResult(definition, verdict, figure, verdict == KpiVerdict.PerClass ? Tally(figure!.Breakdown) : null));
        }

        return results;
    }

    /// <summary>The verdict on one KPI's figure.</summary>
    public static KpiVerdict Verdict(KpiDefinition definition, KpiFigure? figure)
    {
        ArgumentNullException.ThrowIfNull(definition);
        if (definition.Code == FillRate)
        {
            return KpiVerdict.NotMeasured;
        }

        if (figure?.Value is not { } value)
        {
            return KpiVerdict.NoData;
        }

        return definition.Code == ForecastAccuracy ? Gate(figure.Breakdown) : Compare(value, definition.Target, definition.Comparison);
    }

    /// <summary>KPI-02: judged per class, never met overall; no data when no class was decided.</summary>
    public static KpiVerdict Gate(IReadOnlyList<KpiPart> classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return classes.Any(c => c.Passed.HasValue) ? KpiVerdict.PerClass : KpiVerdict.NoData;
    }

    /// <summary>KPI-02: the classes that pass the gate among those the newest training decided.</summary>
    public static ClassTally Tally(IReadOnlyList<KpiPart> classes)
    {
        ArgumentNullException.ThrowIfNull(classes);
        return new ClassTally(classes.Count(c => c.Passed == true), classes.Count(c => c.Passed.HasValue));
    }

    /// <summary>A figure against its target: at least the target, or at most.</summary>
    public static KpiVerdict Compare(decimal value, decimal target, KpiComparison comparison)
    {
        var met = comparison == KpiComparison.AtLeast ? value >= target : value <= target;
        return met ? KpiVerdict.Met : KpiVerdict.NotMet;
    }
}
