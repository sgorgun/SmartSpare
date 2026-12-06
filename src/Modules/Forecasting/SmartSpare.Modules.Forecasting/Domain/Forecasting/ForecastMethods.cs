namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>The forecasting methods compared by the backtest (STAGE_8_PLAN 3.1; the ML model joins in 8f1).</summary>
internal enum ForecastMethodKind
{
    Zero,
    Naive,
    SeasonalNaive,
    Ma3,
    Ses,
    Croston,
    Sba,
    Tsb,
    FastTree,

    /// <summary>The mean of TSB and the ML model (STAGE_8_PLAN 15.15): a combination, a candidate per series like the others.</summary>
    TsbFastTree,
}

/// <summary>
/// The statistical baselines of STAGE_8_PLAN 3.1, pure and deterministic: each fits on the history before an origin and
/// returns <c>horizon</c> forecasts. All but the seasonal naive give a flat forecast. Croston and SBA follow the
/// formulation of the owner's earlier analysis (<c>carparts_analysis.py</c>): the size and the interval are smoothed with
/// α at each demand, initialised with the first demand and the periods up to it, so the Car Parts cross-check of 15.10
/// compares like with like.
/// </summary>
internal static class ForecastMethods
{
    /// <summary>The smoothing constant of Croston, SBA and TSB (Syntetos &amp; Boylan's usual 0.1).</summary>
    public const double IntermittentAlpha = 0.1;

    /// <summary>The probability smoothing constant of TSB (Teunter, Syntetos &amp; Babai 2011).</summary>
    public const double TsbBeta = 0.1;

    /// <summary>The grid the SES α is chosen from by in-sample one-step squared error.</summary>
    public static readonly IReadOnlyList<double> SesGrid = Enumerable.Range(1, 10).Select(i => Math.Round(i * 0.05, 2)).ToList().AsReadOnly();

    /// <summary>The baselines every series is backtested with.</summary>
    public static readonly IReadOnlyList<ForecastMethodKind> Baselines = new List<ForecastMethodKind>
    {
        ForecastMethodKind.Zero, ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive, ForecastMethodKind.Ma3,
        ForecastMethodKind.Ses, ForecastMethodKind.Croston, ForecastMethodKind.Sba, ForecastMethodKind.Tsb,
    }.AsReadOnly();

    /// <summary>The benchmarks of the BA (KPI-02): the ML model is promoted only if it beats the best of these by 10 %.</summary>
    public static readonly IReadOnlyList<ForecastMethodKind> BaBenchmarks = new List<ForecastMethodKind>
    {
        ForecastMethodKind.Zero, ForecastMethodKind.Ma3, ForecastMethodKind.Ses, ForecastMethodKind.Croston, ForecastMethodKind.Sba,
    }.AsReadOnly();

    /// <summary>Forecasts <paramref name="horizon"/> periods after <paramref name="history"/> with a baseline.</summary>
    /// <param name="method">A baseline (not the ML model).</param>
    /// <param name="history">The periods before the origin, oldest first.</param>
    /// <param name="horizon">How many periods to forecast.</param>
    /// <param name="seasonalPeriod">52 for weekly series, 12 for monthly ones (Car Parts).</param>
    public static double[] Forecast(ForecastMethodKind method, IReadOnlyList<double> history, int horizon, int seasonalPeriod = 52)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentOutOfRangeException.ThrowIfLessThan(horizon, 1);
        if (method == ForecastMethodKind.SeasonalNaive)
        {
            return SeasonalNaive(history, horizon, seasonalPeriod);
        }

        var level = method switch
        {
            ForecastMethodKind.Zero => 0,
            ForecastMethodKind.Naive => history.Count == 0 ? 0 : history[^1],
            ForecastMethodKind.Ma3 => MovingAverage(history, 3),
            ForecastMethodKind.Ses => Ses(history, BestSesAlpha(history)),
            ForecastMethodKind.Croston => Croston(history, IntermittentAlpha),
            ForecastMethodKind.Sba => Croston(history, IntermittentAlpha) * (1 - (IntermittentAlpha / 2)),
            ForecastMethodKind.Tsb => Tsb(history, IntermittentAlpha, TsbBeta),
            _ => throw new ArgumentOutOfRangeException(nameof(method), method, "Not a baseline; the ML model forecasts in Infrastructure/Ml."),
        };
        return [.. Enumerable.Repeat(Math.Max(0, level), horizon)];
    }

    /// <summary>
    /// The served method's forecast over the horizon (a forecast run, and a typed-in series, 8g2d): the model's own forecast, its
    /// mean with TSB for the combination, or a baseline. Without the model's forecast a method that uses it falls back to TSB, so
    /// nothing is ever served as the model that the model did not forecast.
    /// </summary>
    public static double[] Served(ForecastMethodKind method, IReadOnlyList<double> history, int horizon, IReadOnlyList<double>? model) => method switch
    {
        ForecastMethodKind.FastTree when model is not null => [.. model.Take(horizon)],
        ForecastMethodKind.TsbFastTree when model is not null =>
            Combine(Forecast(ForecastMethodKind.Tsb, history, horizon, BacktestDesign.Weekly.SeasonalPeriod), [.. model.Take(horizon)]),
        _ => Forecast(MethodChoices.UsesModel(method) ? ForecastMethodKind.Tsb : method, history, horizon, BacktestDesign.Weekly.SeasonalPeriod),
    };

    /// <summary>The combination of two forecasts of the same horizon: their mean per period (STAGE_8_PLAN 15.15).</summary>
    public static double[] Combine(IReadOnlyList<double> first, IReadOnlyList<double> second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if (first.Count != second.Count)
        {
            throw new ArgumentException("A combination needs forecasts of the same horizon.", nameof(second));
        }

        return [.. first.Select((x, h) => (x + second[h]) / 2)];
    }

    /// <summary>The same period one season earlier; the naive forecast while the history is shorter than a season.</summary>
    public static double[] SeasonalNaive(IReadOnlyList<double> history, int horizon, int seasonalPeriod)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (history.Count < seasonalPeriod)
        {
            return Forecast(ForecastMethodKind.Naive, history, horizon);
        }

        var forecast = new double[horizon];
        for (var h = 1; h <= horizon; h++)
        {
            // The period t + h of last season is index Count - 1 + h - period; beyond one season it repeats the season.
            var index = history.Count - seasonalPeriod + ((h - 1) % seasonalPeriod);
            forecast[h - 1] = history[index];
        }

        return forecast;
    }

    /// <summary>The mean of the last <paramref name="window"/> periods (of all of them if fewer).</summary>
    public static double MovingAverage(IReadOnlyList<double> history, int window)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (history.Count == 0)
        {
            return 0;
        }

        var take = Math.Min(window, history.Count);
        var sum = 0.0;
        for (var t = history.Count - take; t < history.Count; t++)
        {
            sum += history[t];
        }

        return sum / take;
    }

    /// <summary>Simple exponential smoothing, initialised with the first period.</summary>
    public static double Ses(IReadOnlyList<double> history, double alpha)
    {
        ArgumentNullException.ThrowIfNull(history);
        if (history.Count == 0)
        {
            return 0;
        }

        var level = history[0];
        for (var t = 1; t < history.Count; t++)
        {
            level += alpha * (history[t] - level);
        }

        return level;
    }

    /// <summary>The α of <see cref="SesGrid"/> with the lowest in-sample one-step squared error; the smallest on ties.</summary>
    public static double BestSesAlpha(IReadOnlyList<double> history)
    {
        ArgumentNullException.ThrowIfNull(history);
        var best = SesGrid[0];
        var bestError = double.MaxValue;
        foreach (var alpha in SesGrid)
        {
            var error = SesInSampleError(history, alpha);
            if (error < bestError - 1e-12)
            {
                best = alpha;
                bestError = error;
            }
        }

        return best;
    }

    /// <summary>Croston's method: smoothed demand size over smoothed interval; 0 before the first demand.</summary>
    public static double Croston(IReadOnlyList<double> history, double alpha)
    {
        ArgumentNullException.ThrowIfNull(history);
        double? size = null;
        var interval = 0.0;
        var sinceLast = 1;
        foreach (var x in history)
        {
            if (x > 0)
            {
                if (size is null)
                {
                    size = x;
                    interval = sinceLast;
                }
                else
                {
                    size += alpha * (x - size.Value);
                    interval += alpha * (sinceLast - interval);
                }

                sinceLast = 1;
            }
            else
            {
                sinceLast++;
            }
        }

        return size is null ? 0 : size.Value / interval;
    }

    /// <summary>
    /// TSB: the demand probability is smoothed every period (towards 1 at a demand, towards 0 otherwise) and the size at each
    /// demand; the forecast is probability × size, so a part that stopped selling decays towards zero (obsolescence).
    /// </summary>
    public static double Tsb(IReadOnlyList<double> history, double alpha, double beta)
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

        if (first < 0)
        {
            return 0;
        }

        var size = history[first];
        var probability = 1.0 / (first + 1);
        for (var t = first + 1; t < history.Count; t++)
        {
            var occurred = history[t] > 0;
            probability += beta * ((occurred ? 1 : 0) - probability);
            if (occurred)
            {
                size += alpha * (history[t] - size);
            }
        }

        return probability * size;
    }

    private static double SesInSampleError(IReadOnlyList<double> history, double alpha)
    {
        if (history.Count < 2)
        {
            return 0;
        }

        var level = history[0];
        var error = 0.0;
        for (var t = 1; t < history.Count; t++)
        {
            var e = history[t] - level;
            error += e * e;
            level += alpha * e;
        }

        return error;
    }
}
