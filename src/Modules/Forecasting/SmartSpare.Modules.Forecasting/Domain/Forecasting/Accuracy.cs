namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>RMSSE, MASE and scaled bias of one forecast window; null where the series has no scale (constant history).</summary>
internal sealed record AccuracyScore(double? Rmsse, double? Mase, double? Bias, double Rmse, double Mae);

/// <summary>
/// The accuracy measures of STAGE_8_PLAN 4.3, all scaled by the in-sample naive one-step error so that series of any
/// volume and with zero weeks can be averaged (Hyndman &amp; Koehler 2006; M5, Makridakis et al. 2022). The in-sample
/// differences start at the series' first non-zero period, as in M5. MAPE is never used: it is undefined on zero weeks.
/// <list type="bullet">
/// <item>RMSSE = √( mean (y − ŷ)² / mean (yₜ − yₜ₋₁)² )</item>
/// <item>MASE = mean |y − ŷ| / mean |yₜ − yₜ₋₁|</item>
/// <item>scaled bias = mean (ŷ − y) / mean |yₜ − yₜ₋₁|: positive over-forecasts, negative under-forecasts</item>
/// </list>
/// </summary>
internal static class Accuracy
{
    public static AccuracyScore Score(IReadOnlyList<double> history, IReadOnlyList<double> actual, IReadOnlyList<double> forecast)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentNullException.ThrowIfNull(forecast);
        if (actual.Count != forecast.Count || actual.Count == 0)
        {
            throw new ArgumentException("Actual and forecast must have the same, non-zero length.", nameof(forecast));
        }

        double squared = 0, absolute = 0, signed = 0;
        for (var h = 0; h < actual.Count; h++)
        {
            var error = forecast[h] - actual[h];
            squared += error * error;
            absolute += Math.Abs(error);
            signed += error;
        }

        var n = actual.Count;
        var (scaleSquared, scaleAbsolute) = Scale(history);
        var rmse = Math.Sqrt(squared / n);
        var mae = absolute / n;
        return scaleAbsolute is > 0
            ? new AccuracyScore(Math.Sqrt(squared / n / scaleSquared!.Value), mae / scaleAbsolute.Value, signed / n / scaleAbsolute.Value, rmse, mae)
            : new AccuracyScore(null, null, null, rmse, mae);
    }

    /// <summary>
    /// The in-sample mean squared and mean absolute naive one-step differences from the first non-zero period; null if
    /// there are fewer than two periods from it or every difference is zero.
    /// </summary>
    public static (double? Squared, double? Absolute) Scale(IReadOnlyList<double> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var first = -1;
        for (var t = 0; t < history.Count; t++)
        {
            if (history[t] > 0)
            {
                first = t;
                break;
            }
        }

        if (first < 0 || history.Count - first < 2)
        {
            return (null, null);
        }

        double squared = 0, absolute = 0;
        for (var t = first + 1; t < history.Count; t++)
        {
            var d = history[t] - history[t - 1];
            squared += d * d;
            absolute += Math.Abs(d);
        }

        var n = history.Count - first - 1;
        return absolute == 0 ? (null, null) : (squared / n, absolute / n);
    }
}
