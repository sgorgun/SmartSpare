namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>The horizon bands the interval is calibrated per (STAGE_8_PLAN 5.1): weeks 1–4, 5–8 and 9–12.</summary>
internal enum HorizonBand
{
    Weeks1To4,
    Weeks5To8,
    Weeks9To12,
}

/// <summary>One backtest error of a selected method: forecast − actual at horizon step <see cref="Step"/> (1-based).</summary>
internal sealed record BacktestError(DemandClass Class, int Step, double Error);

/// <summary>The 10 % and 90 % quantiles of the errors (forecast − actual) of one class and band.</summary>
internal sealed record ErrorQuantiles(double Lower, double Upper);

/// <summary>A forecast period with its 80 % interval.</summary>
internal sealed record IntervalForecast(double Forecast, double Lower, double Upper);

/// <summary>
/// The uncertainty of a forecast (STAGE_8_PLAN 5.1): an empirical 80 % interval from the backtest errors of the selected
/// methods per demand class and horizon band, and σ, the series' one-step-ahead RMSE floored at its class median so that a
/// sparse series is not given false certainty. Maintenance demand is deterministic and adds no width.
/// </summary>
internal static class ForecastUncertainty
{
    public static HorizonBand BandOf(int step) => step switch
    {
        <= 4 => HorizonBand.Weeks1To4,
        <= 8 => HorizonBand.Weeks5To8,
        _ => HorizonBand.Weeks9To12,
    };

    /// <summary>The 10 % and 90 % quantiles of the errors per class and band (linear interpolation, type 7).</summary>
    public static IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Calibrate(IEnumerable<BacktestError> errors)
    {
        ArgumentNullException.ThrowIfNull(errors);
        return errors
            .GroupBy(e => (e.Class, BandOf(e.Step)))
            .ToDictionary(g => g.Key, g =>
            {
                var sorted = g.Select(e => e.Error).Order().ToArray();
                return new ErrorQuantiles(Quantile(sorted, 0.1), Quantile(sorted, 0.9));
            });
    }

    /// <summary>
    /// The interval of a forecast: actual ≈ forecast − error, so the bounds are forecast − q90 and forecast − q10, floored at
    /// zero. Without a calibration for the class and band the interval is the forecast itself.
    /// </summary>
    public static IntervalForecast[] Interval(
        IReadOnlyList<double> forecast, DemandClass demandClass, IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> quantiles)
    {
        ArgumentNullException.ThrowIfNull(forecast);
        ArgumentNullException.ThrowIfNull(quantiles);
        var result = new IntervalForecast[forecast.Count];
        for (var i = 0; i < forecast.Count; i++)
        {
            var f = forecast[i];
            result[i] = quantiles.TryGetValue((demandClass, BandOf(i + 1)), out var q)
                ? new IntervalForecast(f, Math.Max(0, f - q.Upper), Math.Max(0, f - q.Lower))
                : new IntervalForecast(f, f, f);
        }

        return result;
    }

    /// <summary>σ of a series: its one-step-ahead RMSE, never below <paramref name="classMedian"/>.</summary>
    public static double Sigma(IReadOnlyList<double> oneStepErrors, double classMedian)
    {
        ArgumentNullException.ThrowIfNull(oneStepErrors);
        var rmse = oneStepErrors.Count == 0 ? 0 : Math.Sqrt(oneStepErrors.Sum(e => e * e) / oneStepErrors.Count);
        return Math.Max(rmse, classMedian);
    }

    /// <summary>The median of the values (the mean of the middle two for an even count); 0 for none.</summary>
    public static double Median(IReadOnlyCollection<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return values.Count == 0 ? 0 : Quantile([.. values.Order()], 0.5);
    }

    /// <summary>The q-quantile of sorted values with linear interpolation between closest ranks (Hyndman &amp; Fan type 7).</summary>
    public static double Quantile(IReadOnlyList<double> sorted, double q)
    {
        ArgumentNullException.ThrowIfNull(sorted);
        if (sorted.Count == 0)
        {
            return 0;
        }

        var position = q * (sorted.Count - 1);
        var lower = (int)Math.Floor(position);
        var upper = (int)Math.Ceiling(position);
        return sorted[lower] + ((position - lower) * (sorted[upper] - sorted[lower]));
    }
}
