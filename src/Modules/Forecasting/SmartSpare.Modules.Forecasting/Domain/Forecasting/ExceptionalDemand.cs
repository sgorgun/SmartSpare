namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// The US08 rule of <c>inventory.find_exceptional_demand_candidates</c> applied to a series' periods (ADR 0034 amendment 10,
/// the cleaning sensitivity on Car Parts): a period whose demand exceeds the mean + <see cref="Sigma"/> sample standard
/// deviations of the series' periods with demand is exceptional, when the series has at least <see cref="MinEvents"/> such
/// periods and their deviation is above zero. In the application a planner flags demand lines and they leave the series; on
/// a dataset of period totals the period is the line, so an exceptional period is removed (set to 0).
/// </summary>
internal static class ExceptionalDemand
{
    public const double Sigma = 3;

    public const int MinEvents = 8;

    /// <summary>The periods of <paramref name="history"/> with every exceptional one removed, and how many were removed.</summary>
    public static (double[] Cleaned, int Removed) Clean(IReadOnlyList<double> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var cleaned = history.ToArray();
        var events = cleaned.Where(x => x > 0).ToList();
        if (events.Count < MinEvents)
        {
            return (cleaned, 0);
        }

        var mean = events.Average();
        var sd = Math.Sqrt(events.Sum(x => (x - mean) * (x - mean)) / (events.Count - 1));
        if (sd <= 0)
        {
            return (cleaned, 0);
        }

        var threshold = mean + (Sigma * sd);
        var removed = 0;
        for (var i = 0; i < cleaned.Length; i++)
        {
            if (cleaned[i] > threshold)
            {
                cleaned[i] = 0;
                removed++;
            }
        }

        return (cleaned, removed);
    }
}
