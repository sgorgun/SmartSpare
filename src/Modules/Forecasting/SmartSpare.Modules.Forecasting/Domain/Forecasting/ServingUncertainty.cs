namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// The uncertainty of what a series serves (STAGE_8_PLAN 5.1): each series' σ (one-step-ahead RMSE floored at its class
/// median) and the 80 % interval's error quantiles per class and horizon band, both from the backtest errors of the method the
/// series serves, on the validation origins only (the test origins are never used). Computed by the training once for each
/// serving policy (each series' choice, and each series' fallback baseline), so a forecast run reads them instead of
/// backtesting again.
/// </summary>
internal sealed record ServingUncertaintyResult(
    IReadOnlyList<double> Sigma, IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles);

internal static class ServingUncertainty
{
    /// <summary>
    /// <paramref name="methodOf"/> gives the method series <c>i</c> serves under the policy; a series without a scored
    /// validation origin for it gets its class median as σ.
    /// </summary>
    public static ServingUncertaintyResult Compute(IReadOnlyList<SeriesResult> series, Func<int, ForecastMethodKind> methodOf)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(methodOf);
        var errors = new List<BacktestError>();
        var oneStep = new List<double>[series.Count];
        for (var i = 0; i < series.Count; i++)
        {
            var method = methodOf(i);
            oneStep[i] = [];
            foreach (var result in series[i].Backtest.Results.Where(r => r.Method == method && r.Set == OriginSet.Validation))
            {
                for (var step = 0; step < result.Forecast.Length && step < result.Actual.Length; step++)
                {
                    var error = result.Forecast[step] - result.Actual[step];
                    errors.Add(new BacktestError(series[i].Class, step + 1, error));
                    if (step == 0)
                    {
                        oneStep[i].Add(error);
                    }
                }
            }
        }

        var raw = oneStep.Select(e => ForecastUncertainty.Sigma(e, 0)).ToArray();
        var medians = series.Select((s, i) => (s.Class, Raw: raw[i], Scored: oneStep[i].Count > 0)).Where(x => x.Scored)
            .GroupBy(x => x.Class).ToDictionary(g => g.Key, g => ForecastUncertainty.Median(g.Select(x => x.Raw).ToList()));
        var sigma = series.Select((s, i) => Math.Max(raw[i], medians.GetValueOrDefault(s.Class))).ToArray();
        return new ServingUncertaintyResult(sigma, ForecastUncertainty.Calibrate(errors));
    }
}
