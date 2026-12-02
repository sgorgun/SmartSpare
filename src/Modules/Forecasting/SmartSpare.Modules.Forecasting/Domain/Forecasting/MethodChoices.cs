namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>The method a series chose on validation, and whether it took its class's best because its history was too short.</summary>
internal sealed record MethodChoice(DemandClass Class, ForecastMethodKind Method, bool ByClassFallback);

/// <summary>How many series of a class (or of all classes, <see cref="Class"/> null) chose a method.</summary>
internal sealed record MethodChoiceCount(DemandClass? Class, ForecastMethodKind Method, int Series, int ByClassFallback, double Share);

/// <summary>
/// The share of a class's series (or of all series, <see cref="Class"/> null) whose chosen method uses the ML model: the model
/// alone or the TSB + model combination (owner, 2 December 2026; STAGE_8_PLAN 15.16). <see cref="SmallSample"/> marks a class
/// with fewer than <see cref="MethodChoices.SmallSampleSeries"/> series, whose figures are cited only with that caveat.
/// </summary>
internal sealed record MlShare(DemandClass? Class, int Series, int ModelAlone, int Combination, double Share, bool SmallSample);

/// <summary>
/// The evidence of how much of the forecast the ML model serves (STAGE_8_PLAN 15.16): every series takes the method that won its
/// own validation origins (or its class's best), so the share of series whose method uses the model is what the model serves,
/// independently of whether it is promoted as a class's model.
/// </summary>
internal static class MethodChoices
{
    /// <summary>A class with fewer series than this is a small sample: its figures are cited with that caveat.</summary>
    public const int SmallSampleSeries = 30;

    /// <summary>Whether a method uses the ML model.</summary>
    public static bool UsesModel(ForecastMethodKind method) =>
        method is ForecastMethodKind.FastTree or ForecastMethodKind.TsbFastTree;

    /// <summary>Series per chosen method, per class and for all classes, most chosen first.</summary>
    public static List<MethodChoiceCount> Counts(IReadOnlyList<MethodChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var counts = new List<MethodChoiceCount>();
        foreach (var group in choices.GroupBy(c => c.Class).OrderBy(g => g.Key))
        {
            counts.AddRange(CountsOf(group.Key, group.ToList()));
        }

        counts.AddRange(CountsOf(null, choices));
        return counts;
    }

    private static IEnumerable<MethodChoiceCount> CountsOf(DemandClass? demandClass, IReadOnlyCollection<MethodChoice> choices) =>
        choices.GroupBy(c => c.Method)
            .Select(m => new MethodChoiceCount(demandClass, m.Key, m.Count(), m.Count(c => c.ByClassFallback), (double)m.Count() / choices.Count))
            .OrderByDescending(c => c.Series).ThenBy(c => c.Method);

    /// <summary>The ML share per class and for all classes (the last row, class null).</summary>
    public static List<MlShare> Shares(IReadOnlyList<MethodChoice> choices)
    {
        ArgumentNullException.ThrowIfNull(choices);
        var shares = choices.GroupBy(c => c.Class).OrderBy(g => g.Key).Select(g => Share(g.Key, g.ToList())).ToList();
        if (choices.Count > 0)
        {
            shares.Add(Share(null, choices));
        }

        return shares;
    }

    private static MlShare Share(DemandClass? demandClass, IReadOnlyCollection<MethodChoice> choices)
    {
        var alone = choices.Count(c => c.Method == ForecastMethodKind.FastTree);
        var combination = choices.Count(c => c.Method == ForecastMethodKind.TsbFastTree);
        return new MlShare(demandClass, choices.Count, alone, combination, (double)(alone + combination) / choices.Count,
            demandClass is not null && choices.Count < SmallSampleSeries);
    }
}
