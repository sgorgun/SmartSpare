namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One week's demand of a part at a hub: sales and repairs, and the planned service kits apart.</summary>
internal readonly record struct DemandWeek(DateOnly WeekStart, decimal Demand, decimal PlannedKits);

/// <summary>
/// The history a person reads (#662): the copies keep only the weeks with a movement, so the weeks between them are shown
/// as the zeros the forecasting input counts them as. Display only; the input fills its own weeks (TrainingData).
/// </summary>
internal static class DemandHistory
{
    /// <summary>
    /// Every week from <paramref name="from"/> up to, not including, <paramref name="until"/> (Mondays), but none before the
    /// series' <paramref name="first"/> known week; empty without one.
    /// </summary>
    public static IReadOnlyList<DemandWeek> EveryWeek(IEnumerable<DemandWeek> stored, DateOnly? first, DateOnly from, DateOnly until)
    {
        ArgumentNullException.ThrowIfNull(stored);
        var weeks = new List<DemandWeek>();
        if (first is not { } start)
        {
            return weeks;
        }

        var known = stored.ToDictionary(w => w.WeekStart);
        for (var week = start > from ? start : from; week < until; week = week.AddDays(7))
        {
            weeks.Add(known.TryGetValue(week, out var demand) ? demand : new DemandWeek(week, 0, 0));
        }

        return weeks;
    }
}
