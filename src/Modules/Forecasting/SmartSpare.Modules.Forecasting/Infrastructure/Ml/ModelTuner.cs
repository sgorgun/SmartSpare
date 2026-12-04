using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>What a search found: every trial's scores, the chosen trial and the learning curve of the chosen set.</summary>
internal sealed record SearchOutcome(
    int SearchId, IReadOnlyList<TrialScore> Trials, TrialScore Chosen, IReadOnlyList<CurvePoint> Curve, int SeriesCount, TimeSpan Duration);

/// <summary>
/// One point of the learning curve: the tree count set, validation RMSSE, RMSE on training and validation rows (units), and what
/// origin 6's trained ensemble actually holds (its tree count, the last tree's leaves and summed split gain).
/// </summary>
internal sealed record CurvePoint(int Trees, double ValidationRmsse, double TrainingRmse, double ValidationRmse, EnsembleStats? Trained = null);

/// <summary>
/// The hyperparameter search of STAGE_8_PLAN 15.1 (PR 8f2b1): the trials of <see cref="HyperparameterSearch"/> are each
/// backtested on the validation origins 1–6 only (15.15), with every feature group, on the series of the training window; the
/// chosen trial has the lowest series-weighted validation RMSSE. Then the learning curve of the chosen set per tree count. The
/// training rows of each origin are built once and shared by all trials; trials run in parallel, each training single-threaded
/// and seeded, so the scores do not depend on the parallelism (ADR 0034 amendment 4). Every trial and the curve are stored.
/// </summary>
internal sealed partial class ModelTuner(ForecastingDbContext db, TimeProvider clock, ILogger<ModelTuner> logger)
{
    public async Task<SearchOutcome> SearchAsync(int trials, int seed, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var window = TrainingWindow.EndingBefore(clock.GetUtcNow());
        var design = BacktestDesign.Weekly;
        var validation = design with { Origins = [.. design.Origins.Take(design.ValidationOrigins)] };
        var data = await TrainingData.LoadAsync(db, window, cancellationToken).ConfigureAwait(false);
        if (data.Count == 0)
        {
            throw new InvalidOperationException("No demand in Forecasting's copy for the training window: nothing to search on.");
        }

        var calendar = await TrainingData.LoadCalendarAsync(db, cancellationToken).ConfigureAwait(false);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var classes = values.Select(v => DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent).ToList();
        var classesByOrigin = values.Select(v => DemandClassifier.ClassesAt(v, validation.Origins)).ToList();
        var originNumber = validation.Origins.Select((o, n) => (o, n)).ToDictionary(x => x.o, x => x.n);
        var start = FastTreeSettings.Default;

        // What was known at each origin (ADR 0034 amendment 7 R1): the class from the weeks before it.
        List<SeriesContext> ContextsAt(int origin) =>
            ModelTrainer.Contexts(data, values, [.. classesByOrigin.Select(c => c[originNumber[origin]])], window, calendar, start.Features);

        var run = new HyperparameterSearchRun { Seed = seed, TrialCount = trials, SeriesCount = data.Count, StartedAt = clock.GetUtcNow() };
        db.Add(run);
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        // The rows depend on the origin and the seed, not on the hyperparameters: built once, read by every trial.
        var rows = validation.Origins.ToDictionary(
            o => o,
            o =>
            {
                var contexts = ContextsAt(o);
                return (Training: FeatureBuilder.TrainingRows(values, contexts, o, design.Horizon, design.SeasonalPeriod, seed),
                        Forecast: values.SelectMany((v, i) => FeatureBuilder.ForecastRows(i, v, contexts[i], o, design.Horizon, design.SeasonalPeriod)).ToList());
            });
        var evaluation = new Evaluation(values, data, classes, classesByOrigin, validation, rows);

        var sets = HyperparameterSearch.Trials(new HyperparameterSet(start.Trees, start.Leaves, start.MinExamplesPerLeaf, start.LearningRate, start.TweediePower), trials, seed);
        var scores = new TrialScore[sets.Count];
        var seconds = new double[sets.Count];
        Parallel.For(0, sets.Count, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = cancellationToken }, t =>
        {
            var trialStarted = Stopwatch.GetTimestamp();
            var (rmsse, mase, _, _, _) = evaluation.Score(Settings(sets[t], seed), measureRmse: false);
            scores[t] = new TrialScore(t, sets[t], rmsse, mase);
            seconds[t] = Stopwatch.GetElapsedTime(trialStarted).TotalSeconds;
            LogTrial(t, rmsse, seconds[t]);
        });

        var chosen = HyperparameterSearch.Choose(scores);
        var curve = new CurvePoint[HyperparameterSearch.CurveTrees.Count];
        Parallel.For(0, curve.Length, new ParallelOptions { MaxDegreeOfParallelism = Environment.ProcessorCount, CancellationToken = cancellationToken }, k =>
        {
            var trees = HyperparameterSearch.CurveTrees[k];
            var (rmsse, _, trainingRmse, validationRmse, trained) = evaluation.Score(Settings(chosen.Set with { Trees = trees }, seed), measureRmse: true);
            curve[k] = new CurvePoint(trees, rmsse, trainingRmse, validationRmse, trained);
        });

        run.ChosenTrial = chosen.Trial;
        run.FinishedAt = clock.GetUtcNow();
        db.AddRange(scores.Select((s, t) => new HyperparameterTrial
        {
            SearchId = run.Id,
            Trial = s.Trial,
            Trees = s.Set.Trees,
            Leaves = s.Set.Leaves,
            MinExamplesPerLeaf = s.Set.MinExamplesPerLeaf,
            LearningRate = (decimal)s.Set.LearningRate,
            TweediePower = (decimal)s.Set.TweediePower,
            ValidationRmsse = Round(s.ValidationRmsse),
            ValidationMase = Round(s.ValidationMase),
            Seconds = Math.Round((decimal)seconds[t], 1),
        }));
        db.AddRange(curve.Select(c => new LearningCurvePoint
        {
            SearchId = run.Id,
            Trees = c.Trees,
            ValidationRmsse = Round(c.ValidationRmsse),
            TrainingRmse = Round(c.TrainingRmse),
            ValidationRmse = Round(c.ValidationRmse),
        }));
        await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        var duration = Stopwatch.GetElapsedTime(started);
        LogDone(run.Id, chosen.Trial, chosen.ValidationRmsse, scores[0].ValidationRmsse, duration.TotalMinutes);
        return new SearchOutcome(run.Id, scores, chosen, curve, data.Count, duration);
    }

    /// <summary>The training settings of a set, with every feature group and the search's seed.</summary>
    public static FastTreeSettings Settings(HyperparameterSet set, int seed)
    {
        ArgumentNullException.ThrowIfNull(set);
        return new FastTreeSettings(set.Trees, set.Leaves, set.MinExamplesPerLeaf, set.LearningRate, set.TweediePower, seed);
    }

    private static decimal Round(double value) => Math.Round((decimal)Math.Clamp(value, -99_999_999, 99_999_999), 4);

    [LoggerMessage(Level = LogLevel.Information, Message = "Search trial {Trial}: validation RMSSE {Rmsse:0.0000}, {Seconds:0.0} s.")]
    private partial void LogTrial(int trial, double rmsse, double seconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "Search {SearchId} done: trial {Chosen} chosen (validation RMSSE {Rmsse:0.0000}, trial 0 {Start:0.0000}), {Minutes:0.0} min.")]
    private partial void LogDone(int searchId, int chosen, double rmsse, double start, double minutes);

    /// <summary>Scores settings on the validation origins from the shared rows.</summary>
    private sealed class Evaluation(
        IReadOnlyList<IReadOnlyList<double>> values, IReadOnlyList<TrainingSeries> data, List<DemandClass> classes,
        List<List<DemandClass?>> classesByOrigin, BacktestDesign validation,
        Dictionary<int, (List<FeatureVector> Training, List<FeatureVector> Forecast)> rows)
    {
        private static readonly IReadOnlyList<ForecastMethodKind> Model = [ForecastMethodKind.FastTree];

        public (double Rmsse, double Mase, double TrainingRmse, double ValidationRmse, EnsembleStats? Trained) Score(FastTreeSettings settings, bool measureRmse)
        {
            var predictions = new Dictionary<(int, int), double[]>();
            double trainingRmse = double.NaN, validationRmse = double.NaN;
            EnsembleStats? trained = null;
            foreach (var origin in validation.Origins)
            {
                var (training, forecastRows) = rows[origin];
                var model = FastTreeModel.Train(training, settings);
                var forecast = FastTreeModel.Predict(model.Content, forecastRows);
                for (var i = 0; i < values.Count; i++)
                {
                    predictions[(i, origin)] = [.. forecast.Skip(i * validation.Horizon).Take(validation.Horizon).Select(f => (double)f)];
                }

                if (measureRmse && origin == validation.Origins[^1])
                {
                    trained = model.Ensemble;
                    trainingRmse = Rmse(FastTreeModel.Predict(model.Content, training), training.Select(r => (double)r.Label));
                    validationRmse = Rmse(forecast, forecastRows.Select(r => values[r.SeriesIndex][r.Time + r.Horizon - 1]));
                }
            }

            var results = values.Select((v, i) => new SeriesResult(data[i].WarehouseId, data[i].GroupId, classes[i],
                RollingOrigin.Run(v, validation, Model, extra: ModelTrainer.ModelForecasters(predictions, i, validation)), classesByOrigin[i])).ToList();
            var (rmsse, mase) = HyperparameterSearch.Overall(BacktestSummary.ByClass(results, Model));
            return (rmsse, mase, trainingRmse, validationRmse, trained);
        }

        private static double Rmse(float[] predicted, IEnumerable<double> actual) =>
            Math.Sqrt(actual.Select((a, k) => (a - predicted[k]) * (a - predicted[k])).Average());
    }
}
