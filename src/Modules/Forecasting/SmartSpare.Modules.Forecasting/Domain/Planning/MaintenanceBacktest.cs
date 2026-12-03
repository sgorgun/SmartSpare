using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting.Domain.Planning;

/// <summary>The two variants of the maintenance projection that are backtested (14.3).</summary>
internal enum MaintenanceVariant
{
    /// <summary>Every projected service's kit, as if every due service became an order.</summary>
    Uncalibrated,

    /// <summary>Calibrated by the attach rate per brand × machine type.</summary>
    AttachRate,
}

/// <summary>
/// One part at one hub around one origin: its planned-kit demand before the origin (the scale), the planned kits that followed
/// in the horizon (the actual), and the projection of both variants for the same weeks.
/// </summary>
internal sealed record MaintenanceSeries(long PartId, double[] History, double[] Actual, double[] Calibrated, double[] Uncalibrated);

/// <summary>The score of one variant over the series of an origin and hub; the means are over the series that have a scale.</summary>
internal sealed record MaintenanceScore(MaintenanceVariant Variant, double? Rmsse, double? Mase, double? Bias, int SeriesScored, int WeeksScored);

/// <summary>
/// The backtest of the maintenance projection (STAGE_8_PLAN 2.3, 14.3, PR 8g1b2): at each rolling origin of the base's design,
/// the projection made as of that origin (a backtest snapshot) is compared with the planned kits of the following weeks
/// (<c>planned_kit_qty</c> of the demand copy), with and without the attach rate, by the measures of the base (RMSSE, MASE,
/// scaled bias). A part counts at an origin when it had a planned kit or a projection in the horizon; a series with no
/// planned kit before the origin has no scale and is left out of the means.
/// </summary>
internal static class MaintenanceBacktest
{
    /// <summary>
    /// The series of one hub at one origin: <paramref name="plannedByPart"/> holds each part's weekly planned kits over the whole
    /// window, <paramref name="projectedByPart"/> each part's projection (calibrated, uncalibrated) for the horizon weeks.
    /// </summary>
    public static IReadOnlyList<MaintenanceSeries> Series(
        IReadOnlyDictionary<long, double[]> plannedByPart,
        IReadOnlyDictionary<long, (double[] Calibrated, double[] Uncalibrated)> projectedByPart,
        int origin,
        int horizon)
    {
        ArgumentNullException.ThrowIfNull(plannedByPart);
        ArgumentNullException.ThrowIfNull(projectedByPart);
        var none = new double[horizon];
        return
        [
            .. plannedByPart.Keys.Union(projectedByPart.Keys).Order().Select(part =>
            {
                var planned = plannedByPart.GetValueOrDefault(part);
                var actual = planned is null ? none : planned.Skip(origin).Take(horizon).Concat(none).Take(horizon).ToArray();
                var (calibrated, uncalibrated) = projectedByPart.TryGetValue(part, out var p) ? p : (none, none);
                return new MaintenanceSeries(part, planned is null ? [] : planned[..Math.Min(origin, planned.Length)], actual, calibrated, uncalibrated);
            })
            .Where(s => s.Actual.Any(v => v > 0) || s.Calibrated.Any(v => v > 0) || s.Uncalibrated.Any(v => v > 0)),
        ];
    }

    /// <summary>Both variants' scores over the series.</summary>
    public static IReadOnlyList<MaintenanceScore> Score(IReadOnlyList<MaintenanceSeries> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return [Score(series, MaintenanceVariant.Uncalibrated), Score(series, MaintenanceVariant.AttachRate)];
    }

    private static MaintenanceScore Score(IReadOnlyList<MaintenanceSeries> series, MaintenanceVariant variant)
    {
        var scores = series
            .Select(s => Accuracy.Score(s.History, s.Actual, variant == MaintenanceVariant.AttachRate ? s.Calibrated : s.Uncalibrated))
            .Where(s => s.Rmsse is not null)
            .ToList();
        return scores.Count == 0
            ? new MaintenanceScore(variant, null, null, null, 0, 0)
            : new MaintenanceScore(
                variant, scores.Average(s => s.Rmsse!.Value), scores.Average(s => s.Mase!.Value), scores.Average(s => s.Bias!.Value),
                scores.Count, scores.Count * series[0].Actual.Length);
    }
}
