using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// The computed part of a training before anything is stored: every series' backtest and choice, the scores per class, the gate on
/// the served policy, σ and the interval quantiles of both serving policies, and the model of the last validation origin.
/// </summary>
internal sealed record PolicyBacktest(
    IReadOnlyList<TrainingSeries> Data, TrainingWindow Window, AgroCalendar Calendar, FastTreeSettings Settings, BacktestDesign Design,
    IReadOnlyList<IReadOnlyList<double>> Values, List<SeriesContext> Contexts, List<SeriesResult> Results, List<MethodScore> Scores,
    PolicyEvaluation Policy, ServingUncertaintyResult Choice, ServingUncertaintyResult Fallback, byte[] ValidationModel,
    Dictionary<int, EnsembleStats> TreesPerOrigin);

/// <summary>The permutation importance per class of every feature and feature group, and the validation rows it was measured on.</summary>
internal sealed record TrainingImportance(
    Dictionary<DemandClass, List<FeatureScore>> Features, Dictionary<DemandClass, List<FeatureScore>> Groups, List<FeatureVector> Rows);

/// <summary>
/// The training's arithmetic without the database (STAGE_8_PLAN 4, ADR 0034): <see cref="ModelTrainer"/> reads its inputs and stores
/// its results, and the inventory simulation (SIMULATION_PROTOCOL.md) calls the same code on its own series. Everything is seeded,
/// so the same inputs give the same model file.
/// </summary>
internal static class TrainingComputation
{
    /// <summary>
    /// Backtests the baselines and the model on every origin, chooses per series, judges the served policy (ADR 0034 amendment 6)
    /// and computes what a forecast run needs of it.
    /// </summary>
    public static PolicyBacktest Backtest(
        IReadOnlyList<TrainingSeries> data, TrainingWindow window, AgroCalendar calendar, FastTreeSettings settings, BacktestDesign design)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(design);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];

        // The serving class from the whole window (R3) for the final model and what is stored per series; the class as of each
        // origin, from the weeks before it, for the features at that origin and the grouping of what is scored (ADR 0034
        // amendment 7 R1, R2).
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var classesByOrigin = values.Select(v => DemandClassifier.ClassesAt(v, design.Origins)).ToList();
        var originNumber = design.Origins.Select((o, n) => (o, n)).ToDictionary(x => x.o, x => x.n);
        var contexts = ModelTrainer.Contexts(data, values, [.. classes.Select(c => (DemandClass?)c)], window, calendar, settings.Features);
        List<SeriesContext> ContextsAt(int origin) =>
            ModelTrainer.Contexts(data, values, [.. classesByOrigin.Select(c => c[originNumber[origin]])], window, calendar, settings.Features);

        var (predictions, validationModel, treesPerOrigin) =
            ModelTrainer.BacktestPredictions(values, ContextsAt, design.Origins, design, settings, keep: LastValidationOrigin(design));
        var results = values.Select((v, i) => new SeriesResult(data[i].WarehouseId, data[i].GroupId, classes[i],
            RollingOrigin.Run(v, design, ModelTrainer.Methods, extra: ModelTrainer.ModelForecasters(predictions, i, design)), classesByOrigin[i])).ToList();
        results = BacktestSummary.WithClassFallback(results, values, design, ModelTrainer.Methods);
        var scores = BacktestSummary.ByClass(results, ModelTrainer.Methods);

        // The gate on the served policy (ADR 0034 amendment 6): chosen on validation origins 1-4, judged on 5-6.
        var policy = PolicyGate.Evaluate(results, values, design, ModelTrainer.Methods);

        // What a forecast run needs for each serving policy: σ per series and the interval's error quantiles (STAGE_8_PLAN 5.1).
        var choice = ServingUncertainty.Compute(results, i => results[i].Backtest.Selected ?? policy.Fallbacks[i]);
        var fallback = ServingUncertainty.Compute(results, i => policy.Fallbacks[i]);
        return new PolicyBacktest(data, window, calendar, settings, design, values, contexts, results, scores, policy, choice, fallback,
            validationModel!, treesPerOrigin);
    }

    /// <summary>
    /// Permutation importance on the validation rows of the last validation origin, per demand class (STAGE_8_PLAN 15.3), with that
    /// origin's features; grouped like every validation table by the class at the first validation origin (ADR 0034 amendment 7 R2),
    /// so a series without demand before it is left out.
    /// </summary>
    public static TrainingImportance Importance(PolicyBacktest backtest)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var (values, results, design, seed) = (backtest.Values, backtest.Results, backtest.Design, backtest.Settings.Seed);
        var origin = LastValidationOrigin(design);
        var contexts = ModelTrainer.Contexts(backtest.Data, values, [.. results.Select(r => r.ClassAt(design.ValidationOrigins - 1))], backtest.Window,
            backtest.Calendar, backtest.Settings.Features);
        var rows = values.SelectMany((v, i) => results[i].ClassAt(0) is null
            ? []
            : FeatureBuilder.ForecastRows(i, v, contexts[i], origin, design.Horizon, design.SeasonalPeriod)).ToList();
        double[] actuals = [.. rows.Select(r => values[r.SeriesIndex][r.Time + r.Horizon - 1])];
        DemandClass ClassOf(int k) => results[rows[k].SeriesIndex].ClassAt(0)!.Value;
        return new TrainingImportance(
            FeatureImportance.Compute(backtest.ValidationModel, rows, actuals, ClassOf, seed),
            FeatureImportance.ComputeGroups(backtest.ValidationModel, rows, actuals, ClassOf, seed),
            rows);
    }

    /// <summary>The model that serves: trained on every week of the window.</summary>
    public static TrainedModel FinalModel(PolicyBacktest backtest)
    {
        ArgumentNullException.ThrowIfNull(backtest);
        var (design, settings) = (backtest.Design, backtest.Settings);
        return FastTreeModel.Train(
            FeatureBuilder.TrainingRows(backtest.Values, backtest.Contexts, backtest.Window.Weeks, design.Horizon, design.SeasonalPeriod, settings.Seed), settings);
    }

    private static int LastValidationOrigin(BacktestDesign design) => design.Origins[design.ValidationOrigins - 1];
}
