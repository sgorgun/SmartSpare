using System.Diagnostics;
using Microsoft.ML;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The inference optimisation of STAGE_8_PLAN 15.4, measured before and after on the run's real input: the model is forced on
/// every series (a measurement only, never the gate: on E1 no class serves the model), with
/// <list type="bullet">
/// <item>features <b>per horizon</b> (before: <see cref="FeatureBuilder.Row"/> for each of the 12 horizons, every rolling window
/// computed 12 times) against <b>shared</b> (after: <see cref="FeatureBuilder.ForecastRows"/>, the history features once per
/// series), which must give the same rows;</item>
/// <item>a <b>PredictionEngine</b> called row by row, series after series, against one <b>batched</b> <c>Transform</c> over an
/// <c>IDataView</c> of all rows (<see cref="FastTreeModel.Predict"/>), which must give the same forecasts.</item>
/// </list>
/// Each path runs once to warm up and then <see cref="Repeats"/> times; the median is reported. The run uses the faster paths.
/// </summary>
internal static class InferenceBenchmark
{
    public const int Repeats = 3;

    private const int Horizon = 12;

    public static async Task<InferenceTimings> RunAsync(ForecastingDbContext context, int modelVersionId, DateTimeOffset asOf, CancellationToken ct)
    {
        var window = TrainingWindow.EndingBefore(asOf);
        var data = await TrainingData.LoadAsync(context, window, ct);
        IReadOnlyList<IReadOnlyList<double>> values = [.. data.Select(s => (IReadOnlyList<double>)s.Weekly)];
        var classes = values.Select(v => (DemandClass?)(DemandClassifier.Classify(v).Class ?? DemandClass.Intermittent)).ToList();
        var calendar = await TrainingData.LoadCalendarAsync(context, ct);
        var contexts = ModelTrainer.Contexts(data, values, classes, window, calendar, FastTreeSettings.Chosen.Features);
        var content = await new DatabaseModelStore(context).LoadAsync(modelVersionId, ct);
        var season = BacktestDesign.Weekly.SeasonalPeriod;

        List<FeatureVector> PerHorizon() =>
            [.. values.SelectMany((v, i) => Enumerable.Range(1, Horizon).Select(h => FeatureBuilder.Row(i, v, contexts[i], window.Weeks, h, season, 0)))];
        List<FeatureVector> Shared() =>
            [.. values.SelectMany((v, i) => FeatureBuilder.ForecastRows(i, v, contexts[i], window.Weeks, Horizon, season))];

        var (perHorizonMs, before) = Median(PerHorizon);
        var (sharedMs, rows) = Median(Shared);
        rows.ShouldBe(before, "the shared features are exactly the per-horizon ones");

        var (engineMs, oneByOne) = Median(() => PredictPerSeries(content, rows));
        var (batchedMs, batched) = Median(() => FastTreeModel.Predict(content, rows));
        var difference = batched.Zip(oneByOne, (a, b) => Math.Abs(a - b)).DefaultIfEmpty(0f).Max();
        difference.ShouldBeLessThan(1e-4f, "both inference paths give the same forecasts");
        return new InferenceTimings(values.Count, rows.Count, perHorizonMs, sharedMs, engineMs, batchedMs, difference);
    }

    /// <summary>The per-request path: one PredictionEngine, called for each row of each series in turn.</summary>
    private static float[] PredictPerSeries(byte[] content, List<FeatureVector> rows)
    {
        var ml = new MLContext(seed: 0);
        using var stream = new MemoryStream(content, writable: false);
        var model = ml.Model.Load(stream, out _);
        using var engine = ml.Model.CreatePredictionEngine<ModelRow, ModelScore>(model);
        var scores = new float[rows.Count];
        for (var k = 0; k < rows.Count; k++)
        {
            scores[k] = Math.Max(0f, engine.Predict(FastTreeModel.ToModelRow(rows[k])).Score);
        }

        return scores;
    }

    private static (double Ms, T Result) Median<T>(Func<T> work)
    {
        var result = work();
        var times = new List<double>();
        for (var r = 0; r < Repeats; r++)
        {
            var started = Stopwatch.GetTimestamp();
            result = work();
            times.Add(Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }

        return (times.Order().ElementAt(Repeats / 2), result);
    }
}

/// <summary>The medians of <see cref="InferenceBenchmark"/> in milliseconds, and the largest difference between the two inference paths.</summary>
internal sealed record InferenceTimings(int Series, int Rows, double PerHorizonFeaturesMs, double SharedFeaturesMs, double PerSeriesEngineMs, double BatchedMs, float LargestDifference);
