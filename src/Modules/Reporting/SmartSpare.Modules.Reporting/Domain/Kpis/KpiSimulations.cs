namespace SmartSpare.Modules.Reporting.Domain.Kpis;

/// <summary>
/// One result of the inventory simulation: the mean of the ten seeds with its 95 % interval, the average stock value of year 1
/// that stands beside every fill rate, and the verdict where the protocol sets a rule.
/// </summary>
internal sealed record SimulatedResult(
    string Label, decimal Value, decimal Lower, decimal Upper, string Unit, decimal? StockValueMillionEur = null, KpiVerdict? Verdict = null);

/// <summary>What the inventory simulation says about a KPI: its results in the order shown, how to read them and where they come from.</summary>
internal sealed record SimulatedKpi(IReadOnlyList<SimulatedResult> Results, string? Note, string Basis);

/// <summary>
/// The primary results of the inventory simulation (docs/ml/SIMULATION_PROTOCOL.md, #645), which the KPI cards show under
/// "Simulated", apart from the figures of the live data. They are fixed: the full run of 24 December 2026, commit 9bc8832e. The
/// committed evidence is docs/ml/simulation; <c>KpiSimulationTests</c> requires every figure here to equal it.
/// </summary>
internal static class KpiSimulations
{
    /// <summary>Our own margin for the second condition of KPI-02, in percentage points; the BA sets none.</summary>
    public const decimal AccuracyMargin = 0.5m;

    private const string Points = "points";

    private const string Source =
        "Simulated on ten generated datasets, not measured on this system's data. Mean with its 95 % interval.";

    private static readonly Dictionary<string, SimulatedKpi> ByCode = Create();

    /// <summary>The simulated results of a KPI; null for a KPI that the simulation does not cover (KPI-03 and KPI-04).</summary>
    public static SimulatedKpi? Of(string code) => ByCode.GetValueOrDefault(code);

    /// <summary>
    /// The protocol's rule: the whole interval must be on the right side of the target, so "at least" reads its lower end and
    /// "at most" its upper end.
    /// </summary>
    public static KpiVerdict Judge(decimal lower, decimal upper, decimal target, KpiComparison comparison) =>
        KpiAssessment.Compare(comparison == KpiComparison.AtLeast ? lower : upper, target, comparison);

    private static Dictionary<string, SimulatedKpi> Create()
    {
        var fillRate = KpiAssessment.Definitions.Single(d => d.Code == KpiAssessment.FillRate);
        var nonMoving = KpiAssessment.Definitions.Single(d => d.Code == KpiAssessment.NonMovingStock);
        return new Dictionary<string, SimulatedKpi>
        {
            [KpiAssessment.FillRate] = new(
                new List<SimulatedResult>
                {
                    Judged(fillRate, new("SmartSpare", 82.38m, 82.02m, 82.74m, "%", 5.41m)),
                    new("Today's rules (AS-IS)", 74.99m, 74.48m, 75.50m, "%", 5.70m),
                    new("SmartSpare minus today's rules", 7.38m, 7.10m, 7.67m, Points),
                },
                "The target is met only if the lower end of the interval reaches it.",
                Source + " Pieces, peak months of year 1; every recommendation is accepted unchanged and on time."),
            [KpiAssessment.ForecastAccuracy] = new(
                new List<SimulatedResult>
                {
                    new("Fill rate with the served forecast", 82.38m, 82.02m, 82.74m, "%", 5.41m),
                    new("Fill rate with the benchmark forecast", 84.36m, 83.93m, 84.78m, "%", 5.81m),
                    new("Served minus benchmark", -1.98m, -2.18m, -1.78m, Points,
                        Verdict: Judge(-2.18m, -1.78m, -AccuracyMargin, KpiComparison.AtLeast)),
                },
                "The BA's second condition: better accuracy without a lower fill rate. The BA sets no margin; the 0.5 points allowed here are our choice.",
                Source + " Pieces, peak months of year 1."),
            [KpiAssessment.NonMovingStock] = new(
                new List<SimulatedResult>
                {
                    Judged(nonMoving, new("Parts still sell at another hub", 7.44m, 7.01m, 7.87m, nonMoving.Unit)),
                    Judged(nonMoving, new("Whole parts stop at every hub", 26.43m, 26.12m, 26.75m, nonMoving.Unit)),
                },
                "The target is met only when the parts still sell at another hub.",
                Source + " SmartSpare with transfers, year 2."),
        };
    }

    private static SimulatedResult Judged(KpiDefinition definition, SimulatedResult result) =>
        result with { Verdict = Judge(result.Lower, result.Upper, definition.Target, definition.Comparison) };
}
