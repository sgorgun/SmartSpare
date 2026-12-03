using System.Globalization;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// How a CI training run is set up (ADR 0034 amendment 5): on an evaluation dataset (E1) the training clock stands at the
/// dataset's as-of date, so the window is the same on every run and every figure reproduces; on the demo dataset
/// (<c>FULL_BACKTEST_DATASET=demo</c>) the run is a smoke check that only has to train and score within a sane band.
/// </summary>
internal static class EvaluationRun
{
    /// <summary>The band every class's model validation RMSSE must fall in on the demo data (amendment 5 item 4).</summary>
    public const double SmokeMin = 0.3;

    public const double SmokeMax = 1.5;

    public static bool IsSmoke => string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_DATASET"), "demo", StringComparison.Ordinal);

    /// <summary>The training clock: the as-of date at 10:00 UTC when one is given, otherwise the real time.</summary>
    public static TimeProvider Clock() =>
        Environment.GetEnvironmentVariable("FULL_BACKTEST_AS_OF") is { Length: > 0 } asOf
            ? new FixedDate(new DateTimeOffset(DateOnly.ParseExact(asOf, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero))
            : TimeProvider.System;

    /// <summary>A clock that stands at one moment for dates while the stopwatch runs on, so durations stay real.</summary>
    private sealed class FixedDate(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
