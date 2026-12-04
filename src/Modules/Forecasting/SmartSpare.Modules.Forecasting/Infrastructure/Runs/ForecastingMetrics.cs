using System.Diagnostics.Metrics;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>
/// The forecast run's duration per phase (NFR02, STAGE_8_PLAN 7): the histogram <c>smartspare.forecast.run.duration</c> in seconds
/// with the tag <c>phase</c> (read, features, inference, plan, write, total). ServiceDefaults exports the meter
/// (<c>ServiceDefaultsExtensions.ForecastingMeter</c>).
/// </summary>
internal sealed class ForecastingMetrics
{
    public const string MeterName = "SmartSpare.Forecasting";

    private readonly Histogram<double> _duration;

    public ForecastingMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        _duration = meterFactory.Create(MeterName).CreateHistogram<double>(
            "smartspare.forecast.run.duration", unit: "s", description: "Duration of a forecast run per phase (NFR02: <= 60 s at 20,000 SKUs).");
    }

    public void Record(RunTimings timings)
    {
        ArgumentNullException.ThrowIfNull(timings);
        Phase("read", timings.ReadMs);
        Phase("features", timings.FeaturesMs);
        Phase("inference", timings.InferenceMs);
        Phase("plan", timings.PlanMs);
        Phase("write", timings.WriteMs);
        Phase("total", timings.TotalMs);
    }

    private void Phase(string phase, double milliseconds) =>
        _duration.Record(milliseconds / 1000, new KeyValuePair<string, object?>("phase", phase));
}
