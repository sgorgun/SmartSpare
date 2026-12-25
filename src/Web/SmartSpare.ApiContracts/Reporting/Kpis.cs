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
    [property: Description("Met, NotMet, NoData (nothing to measure yet) or PerClass (KPI-02: judged per demand class, no overall verdict).")] string Status,
    [property: Description("The figure, in Unit; null for NoData and PerClass.")] decimal? Value,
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
    [property: Description("What a verdict must be read with: DemoData (KPI-02, KPI-04, KPI-05: the figure rests on the generated demo dataset), ComputingTimeOnly (KPI-03: the planner's own work is not included) or Simulated (KPI-01: the figure comes from the inventory simulation); null otherwise.")] string? Qualifier = null,
    [property: Description("What the inventory simulation says about the KPI (KPI-01, KPI-02, KPI-05), apart from the figure of the live data; null otherwise.")] KpiSimulation? Simulation = null,
    [property: Description("KPI-04 only: the individual decisions and the purchases accepted in batches, which the figure counts together; null otherwise.")] KpiDecisionModes? DecisionModes = null);

/// <summary>KPI-04's decisions by how they were made (#657). The KPI's figure counts both.</summary>
[Description("KPI-04's decisions by how they were made: one by one, or accepted in batches. A batch can only accept, so the individual rate is shown apart.")]
public sealed record KpiDecisionModes(
    [property: Description("Recommendations decided one by one.")] long IndividualDecisions,
    [property: Description("Share of them accepted without change, in percent; null without individual decisions.")] decimal? IndividualAcceptanceRate,
    [property: Description("Purchases accepted in batches.")] long BatchAccepted);

/// <summary>One part of a KPI's figure: a demand class (KPI-02), a month (KPI-04) or a hub (KPI-05).</summary>
[Description("The KPI's figure for one demand class, month or hub.")]
public sealed record KpiBreakdown(
    [property: Description("The demand class, the month (yyyy-MM) or the hub code.")] string Label,
    [property: Description("The figure for this part, in the card's unit.")] decimal? Value,
    [property: Description("KPI-02 only: whether this class passed the 10 % gate.")] bool? Passed,
    [property: Description("KPI-04 only: decisions in the month.")] long? Count);

/// <summary>The inventory simulation's results on a KPI (#645). They are fixed and never follow the data of the installation.</summary>
[Description("Simulated results on a KPI, from the inventory simulation (docs/ml/SIMULATION_RESULTS.md). They do not come from the system's own data.")]
public sealed record KpiSimulation(
    [property: Description("The results that are read together, in the order to show them.")] IReadOnlyList<KpiSimulatedResult> Results,
    [property: Description("What the results must be read with; null when there is nothing to add.")] string? Note,
    [property: Description("What was simulated and what the figures are.")] string Basis);

/// <summary>One simulated result: the mean of ten generated datasets with its 95 % interval.</summary>
[Description("One simulated result: the mean of ten generated datasets with its 95 % interval.")]
public sealed record KpiSimulatedResult(
    [property: Description("What was measured or compared.")] string Label,
    [property: Description("The mean, in Unit.")] decimal Value,
    [property: Description("The lower end of the 95 % interval.")] decimal Lower,
    [property: Description("The upper end of the 95 % interval.")] decimal Upper,
    [property: Description("%, % of stock value, or points (a difference of two percentages).")] string Unit,
    [property: Description("The average stock value of year 1 in millions of euros, beside every fill rate; null for the other results.")] decimal? StockValueMillionEur,
    [property: Description("Met or NotMet by the rule fixed before the run; null for a result without a rule.")] string? Status);

/// <summary>What the verdict of a KPI card must be read with (#649).</summary>
public static class KpiQualifiers
{
    public const string DemoData = "DemoData";
    public const string ComputingTimeOnly = "ComputingTimeOnly";
    public const string Simulated = "Simulated";
}

/// <summary>The statuses of a KPI card.</summary>
public static class KpiStatuses
{
    public const string Met = "Met";
    public const string NotMet = "NotMet";
    public const string NoData = "NoData";
    public const string PerClass = "PerClass";
}
