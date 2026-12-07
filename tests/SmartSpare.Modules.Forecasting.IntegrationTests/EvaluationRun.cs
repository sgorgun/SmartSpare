using System.Globalization;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// How a CI training run is set up (ADR 0034 amendment 5): on an evaluation dataset (E1) the training clock stands at the
/// dataset's as-of date, so the window is the same on every run and every figure reproduces; on the demo dataset
/// (<c>FULL_BACKTEST_DATASET=demo</c>) the run is a smoke check that only has to train and score within a sane band.
/// </summary>
internal static class EvaluationRun
{
    /// <summary>
    /// Whether the ablation runs (FULL_BACKTEST_ABLATION, set by tools/ml_backtest.sh from CI's changes job): on push to main,
    /// weekly, on demand and on a PR that changes the features or the preprocessing; on other PRs the training, the baselines,
    /// the gate and the exact reproduction of every other recorded figure still run (owner, 6 December 2026).
    /// </summary>
    public static bool WithAblation => !string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_ABLATION"), "false", StringComparison.Ordinal);

    /// <summary>The band every class's model validation RMSSE must fall in on the demo data (amendment 5 item 4).</summary>
    public const double SmokeMin = 0.3;

    public const double SmokeMax = 1.5;

    /// <summary>
    /// Whether this run opens the test origins 7-8 for the pre-registered final test (STAGE_8_PLAN 15.17, ADR 0034 amendment 9): only
    /// on E1 and only when FULL_BACKTEST_FINAL_TEST is <c>open</c>, which CI sets only for a manual run from main with the input
    /// <c>final_test</c> (the owner's go, run once). Every other run reads validation only.
    /// </summary>
    public static bool OpensTestOrigins =>
        string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_FINAL_TEST"), "open", StringComparison.Ordinal)
        && string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_AS_OF"), "2026-12-04", StringComparison.Ordinal);

    public static bool IsSmoke => string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_DATASET"), "demo", StringComparison.Ordinal);

    /// <summary>The training clock: the as-of date at 10:00 UTC when one is given, otherwise the real time.</summary>
    public static TimeProvider Clock() =>
        Environment.GetEnvironmentVariable("FULL_BACKTEST_AS_OF") is { Length: > 0 } asOf
            ? new FixedDate(new DateTimeOffset(DateOnly.ParseExact(asOf, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero))
            : TimeProvider.System;

    /// <summary>
    /// The weeks no method is scored on (ADR 0034 amendment 7 point 3): on E1 (as of 2026-12-04) its two go-live weeks, the demo's
    /// live sales without the seasonal weight and capped by stock (censored demand, #406); none otherwise.
    /// </summary>
    public static IReadOnlyCollection<DateOnly> UnscoredWeeks() =>
        string.Equals(Environment.GetEnvironmentVariable("FULL_BACKTEST_AS_OF"), "2026-12-04", StringComparison.Ordinal)
            ? [new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 23)]
            : [];

    /// <summary>A clock that stands at one moment for dates while the stopwatch runs on, so durations stay real.</summary>
    private sealed class FixedDate(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
