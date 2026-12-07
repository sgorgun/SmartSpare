using System.Globalization;

namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>A run that ended Failed in a pass over the waiting runs: its id and the error the planner sees.</summary>
internal sealed record FailedRun(long RunId, string Error);

/// <summary>
/// What one pass over the waiting forecast runs did (ADR 0035): how many runs it executed and which of them ended Failed. A job
/// that runs a forecast fails when any run it executed failed (STAGE_8_PLAN 15.41 item 4), so a Container Apps job or the demo
/// pipeline reports the failure instead of succeeding after a failed run, which hid F29.
/// </summary>
internal sealed record ForecastRunDrain(int Executed, IReadOnlyList<FailedRun> Failed)
{
    /// <summary>The job's failure message, or null when every executed run succeeded (or none was executed).</summary>
    public string? FailureMessage => Failed.Count switch
    {
        0 => null,
        1 => string.Create(CultureInfo.InvariantCulture, $"Forecast run {Failed[0].RunId} ended Failed: {Failed[0].Error}"),
        _ => string.Create(CultureInfo.InvariantCulture,
            $"{Failed.Count} of {Executed} forecast runs ended Failed: {string.Join("; ", Failed.Select(f => string.Create(CultureInfo.InvariantCulture, $"run {f.RunId}: {f.Error}")))}"),
    };
}
