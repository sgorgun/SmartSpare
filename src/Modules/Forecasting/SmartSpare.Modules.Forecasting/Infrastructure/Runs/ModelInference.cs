using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>
/// The model's part of a forecast run without the database: the features of the series it serves and their forecasts in one batch.
/// </summary>
internal static class ModelInference
{
    /// <summary>The training's direct horizon: the model forecasts weeks 1-12 from the last week of history.</summary>
    public const int Horizon = 12;

    /// <summary>The feature rows of <paramref name="indexes"/>, <see cref="Horizon"/> per series; the features need every series (peer demand).</summary>
    public static List<FeatureVector> Rows(
        IReadOnlyList<TrainingSeries> data, IReadOnlyList<IReadOnlyList<double>> values, IReadOnlyList<DemandClass> classes, IReadOnlyList<int> indexes,
        TrainingWindow window, AgroCalendar calendar, FeatureGroups features)
    {
        ArgumentNullException.ThrowIfNull(window);
        var contexts = ModelTrainer.Contexts(data, values, [.. classes.Select(c => (DemandClass?)c)], window, calendar, features);
        return indexes.SelectMany(i => FeatureBuilder.ForecastRows(i, values[i], contexts[i], window.Weeks, Horizon, BacktestDesign.Weekly.SeasonalPeriod)).ToList();
    }

    /// <summary>The model's weekly forecasts by series index, never negative.</summary>
    public static Dictionary<int, double[]> Predict(byte[] model, IReadOnlyList<FeatureVector> rows, IReadOnlyList<int> indexes)
    {
        ArgumentNullException.ThrowIfNull(indexes);
        var predictions = FastTreeModel.Predict(model, rows);
        var forecasts = new Dictionary<int, double[]>();
        for (var k = 0; k < indexes.Count; k++)
        {
            forecasts[indexes[k]] = [.. predictions.Skip(k * Horizon).Take(Horizon).Select(p => Math.Max(0, (double)p))];
        }

        return forecasts;
    }
}
