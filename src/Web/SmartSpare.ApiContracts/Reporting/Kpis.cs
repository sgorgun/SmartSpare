using System.ComponentModel;

namespace SmartSpare.ApiContracts.Reporting;

/// <summary>The KPI dashboard (STAGE_9_PLAN 1): the BA's five business KPIs, each with its target and whether it is met.</summary>
[Description("The five business KPIs of the BA (section 2.1), each with its figure, target and status.")]
public sealed record KpiDashboard(
    [property: Description("KPI-01 to KPI-05, in that order.")] IReadOnlyList<KpiCard> Kpis,
    [property: Description("When the figures were read.")] DateTimeOffset GeneratedAt);

/// <summary>One KPI: its figure against the target and the verdict, with what the figure rests on.</summary>
[Description("One KPI with its figure, target, status and basis.")]
public sealed record KpiCard(
    [property: Description("KPI-01 to KPI-05.")] string Code,
    [property: Description("The KPI's name in the BA.")] string Title,
    [property: Description("Met, NotMet, NoData (nothing to measure yet), NotMeasured (the system cannot measure it) or PerClass (KPI-02: judged per demand class, no overall verdict).")] string Status,
    [property: Description("The figure, in Unit; null for NoData, NotMeasured and PerClass.")] decimal? Value,
    [property: Description("%, minutes or % lower RMSSE.")] string Unit,
    [property: Description("The BA's target, in Unit.")] decimal Target,
    [property: Description("AtLeast (the figure must reach the target) or AtMost (it must stay at or below it).")] string Comparison,
    [property: Description("What the figure is and where it comes from, in plain language.")] string Basis,
    [property: Description("The moment the figure describes (the training, the run, the last decision); null without data.")] DateTimeOffset? AsOf,
    [property: Description("What the figure rests on: series, decisions or hubs; null without data.")] long? SampleSize,
    [property: Description("The figure per demand class, month or hub.")] IReadOnlyList<KpiBreakdown> Breakdown,
    [property: Description("KPI-02 only: the demand classes that pass the 10 % gate; null otherwise.")] int? ClassesPassing = null,
    [property: Description("KPI-02 only: the demand classes the newest training decided; null otherwise.")] int? ClassesDecided = null,
    [property: Description("KPI-03 only: the id of the forecast run the figure comes from; null otherwise.")] long? SourceId = null,
    [property: Description("What a Met or NotMet must be read with: DemoData (KPI-04, KPI-05: the figure rests on the generated demo dataset) or ComputingTimeOnly (KPI-03: the planner's own work is not included); null otherwise.")] string? Qualifier = null);

/// <summary>One part of a KPI's figure: a demand class (KPI-02), a month (KPI-04) or a hub (KPI-05).</summary>
[Description("The KPI's figure for one demand class, month or hub.")]
public sealed record KpiBreakdown(
    [property: Description("The demand class, the month (yyyy-MM) or the hub code.")] string Label,
    [property: Description("The figure for this part, in the card's unit.")] decimal? Value,
    [property: Description("KPI-02 only: whether this class passed the 10 % gate.")] bool? Passed,
    [property: Description("KPI-04 only: decisions in the month.")] long? Count);

/// <summary>What the verdict of a KPI card must be read with (#649).</summary>
public static class KpiQualifiers
{
    public const string DemoData = "DemoData";
    public const string ComputingTimeOnly = "ComputingTimeOnly";
}

/// <summary>The statuses of a KPI card.</summary>
public static class KpiStatuses
{
    public const string Met = "Met";
    public const string NotMet = "NotMet";
    public const string NoData = "NoData";
    public const string NotMeasured = "NotMeasured";
    public const string PerClass = "PerClass";
}
