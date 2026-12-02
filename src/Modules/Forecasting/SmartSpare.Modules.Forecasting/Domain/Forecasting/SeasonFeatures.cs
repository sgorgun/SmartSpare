namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// The feature groups added after the first backtest (STAGE_8_PLAN 15.15), each switched off for the ablation: a group that is
/// off enters the model as a constant, which no tree can split on, so the model is the one without it.
/// </summary>
[Flags]
internal enum FeatureGroups
{
    /// <summary>The 8f1b feature set: history, season position, hub, brand and demand class.</summary>
    None = 0,

    /// <summary>The part's category.</summary>
    Category = 1,

    /// <summary>The agricultural calendar of the target week: season phase, seasonal weight, weeks to the harvest.</summary>
    Calendar = 2,

    /// <summary>The demand of the other series of the same hub and category (pooled analogue demand).</summary>
    PeerDemand = 4,

    All = Category | Calendar | PeerDemand,
}

/// <summary>One ISO week of the agricultural calendar (<c>ref.agro_calendar_week</c>): its season phase and seasonal weight.</summary>
internal sealed record AgroCalendarWeek(int IsoWeek, string Phase, double Weight);

/// <summary>
/// The agricultural calendar the model reads (STAGE_8_PLAN 15.15): for each position of the season (0 = ISO week 1) the
/// phase, the seasonal weight and the weeks until the next harvest week (0 within the harvest). Week 53 takes week 52's
/// values, as the season positions of the features have 52 weeks.
/// </summary>
internal sealed class AgroCalendar
{
    public const string HarvestPhase = "HARVEST";

    private const int Weeks = 52;

    private readonly string[] phases = new string[Weeks];
    private readonly double[] weights = new double[Weeks];
    private readonly int[] weeksToHarvest = new int[Weeks];

    public AgroCalendar(IEnumerable<AgroCalendarWeek> weeks)
    {
        ArgumentNullException.ThrowIfNull(weeks);
        var byWeek = weeks.Where(w => w.IsoWeek is >= 1 and <= Weeks).ToDictionary(w => w.IsoWeek);
        for (var p = 0; p < Weeks; p++)
        {
            var week = byWeek.GetValueOrDefault(p + 1);
            phases[p] = week?.Phase ?? "NONE";
            weights[p] = week?.Weight ?? 1.0;
        }

        var harvest = Enumerable.Range(0, Weeks).Where(p => phases[p] == HarvestPhase).ToList();
        for (var p = 0; p < Weeks; p++)
        {
            weeksToHarvest[p] = harvest.Count == 0 ? Weeks : harvest.Min(h => (h - p + Weeks) % Weeks);
        }
    }

    public string PhaseAt(int seasonPosition) => phases[Index(seasonPosition)];

    public double WeightAt(int seasonPosition) => weights[Index(seasonPosition)];

    public int WeeksToHarvestAt(int seasonPosition) => weeksToHarvest[Index(seasonPosition)];

    private static int Index(int seasonPosition) => ((seasonPosition % Weeks) + Weeks) % Weeks;
}

/// <summary>
/// Pooled analogue demand (STAGE_8_PLAN 15.15): for each series, the mean demand per period of the other series of the same
/// hub and category. Series are already pooled by the demand key (ADR 0027), so this adds what similar parts at the same hub
/// sell; a series alone in its hub and category gets zeros.
/// </summary>
internal static class PeerDemand
{
    public static IReadOnlyList<double[]> Build(IReadOnlyList<IReadOnlyList<double>> series, IReadOnlyList<(string Hub, string Category)> keys)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(keys);
        if (series.Count != keys.Count)
        {
            throw new ArgumentException("Every series needs its hub and category.", nameof(keys));
        }

        var peers = new double[series.Count][];
        foreach (var group in Enumerable.Range(0, series.Count).GroupBy(i => keys[i]))
        {
            var members = group.ToList();
            var length = members.Max(i => series[i].Count);
            var total = new double[length];
            foreach (var i in members)
            {
                for (var t = 0; t < series[i].Count; t++)
                {
                    total[t] += series[i][t];
                }
            }

            foreach (var i in members)
            {
                var own = series[i];
                peers[i] = members.Count == 1
                    ? new double[own.Count]
                    : [.. Enumerable.Range(0, own.Count).Select(t => (total[t] - own[t]) / (members.Count - 1))];
            }
        }

        return peers;
    }
}
