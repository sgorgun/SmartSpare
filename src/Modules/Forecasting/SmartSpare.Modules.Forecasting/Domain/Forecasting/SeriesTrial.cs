namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// How a typed-in series is served (8g2d): the method, whether the gate promoted it (its class's served policy passed), and the
/// σ and interval calibration of that policy.
/// </summary>
internal sealed record TrialServing(
    ForecastMethodKind Method, bool Promoted, double Sigma, IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles);

/// <summary>One forecast week of a typed-in series: week 1 is the week after its last week; the 80 % interval.</summary>
internal sealed record TrialWeek(int Week, double Forecast, double Lower, double Upper);

/// <summary>
/// The forecast of a typed-in series: its demand class, the served method and its weekly forecast with the interval; the
/// safety stock and reorder point when a lead time was given; and, when the model could score the series, the model's own
/// forecast and the TSB + model mean, for comparison only (not promoted by the gate unless <see cref="Promoted"/> says so).
/// </summary>
internal sealed record TrialForecast(
    DemandClass Class,
    ForecastMethodKind Method,
    bool Promoted,
    IReadOnlyList<TrialWeek> Weeks,
    PlanFigures? Plan,
    IReadOnlyList<double>? Model,
    IReadOnlyList<double>? TsbModelMean);

/// <summary>
/// "Try a series" (STAGE_8_PLAN 15.11 and 15.36, 8g2d), pure: a planner's weekly history is classified, forecast 12 weeks
/// ahead by the method its class serves, given the interval of that serving policy and, with a lead time, the safety stock and
/// reorder point of the planning policy: the same arithmetic as a forecast run (<see cref="ForecastMethods.Served"/>,
/// <see cref="RunPlanner"/>), for one series of one part. The model's forecast is shown beside it for comparison; it is served
/// only where the gate promoted it.
/// </summary>
internal static class SeriesTrial
{
    /// <summary>The forecast horizon: the model's direct horizon.</summary>
    public const int Horizon = 12;

    /// <summary>The longest history accepted: five years of weeks.</summary>
    public const int MaxWeeks = 260;

    /// <summary>The demand class of a history; a series without a class yet (too little demand) is treated as intermittent, as in a run.</summary>
    public static DemandClass Classify(IReadOnlyList<double> history) => DemandClassifier.Classify(history).Class ?? DemandClass.Intermittent;

    public static TrialForecast Forecast(
        IReadOnlyList<double> history, DemandClass demandClass, TrialServing serving, IReadOnlyList<double>? model, double? leadTimeWeeks,
        double serviceLevel, double reviewWeeks)
    {
        ArgumentNullException.ThrowIfNull(history);
        ArgumentNullException.ThrowIfNull(serving);
        if (history.Count == 0 || history.Count > MaxWeeks || !history.Any(w => w > 0) || history.Any(w => w < 0 || !double.IsFinite(w)))
        {
            throw new ArgumentException("A history is 1 to 260 weeks of non-negative quantities, at least one above zero.", nameof(history));
        }

        if (model is not null && model.Count < Horizon)
        {
            throw new ArgumentException("The model forecasts the whole horizon.", nameof(model));
        }

        var baseForecast = ForecastMethods.Served(serving.Method, history, Horizon, model);
        var series = new ServedSeries(0, 0, demandClass, serving.Method, false, baseForecast, serving.Sigma, serving.Quantiles);
        var part = new PartInputs(0, 1, new double[Horizon], leadTimeWeeks ?? 0, leadTimeWeeks is null ? "none" : "given", null);
        var planned = RunPlanner.Plan(series, new List<PartInputs> { part }, serviceLevel, reviewWeeks)[0];
        var weeks = planned.Weeks.Select(w => new TrialWeek(w.Week + 1, w.Total, w.Lower, w.Upper)).ToList();
        if (model is null)
        {
            return new TrialForecast(demandClass, serving.Method, serving.Promoted, weeks, leadTimeWeeks is null ? null : planned.Plan.Figures, null, null);
        }

        var own = model.Take(Horizon).Select(v => Math.Max(0, v)).ToList();
        var mean = ForecastMethods.Combine(ForecastMethods.Forecast(ForecastMethodKind.Tsb, history, Horizon, BacktestDesign.Weekly.SeasonalPeriod), own).ToList();
        return new TrialForecast(demandClass, serving.Method, serving.Promoted, weeks, leadTimeWeeks is null ? null : planned.Plan.Figures, own, mean);
    }
}
