using System.ComponentModel;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>A forecast run's state (ADR 0035): the reply of the asynchronous request-reply.</summary>
[Description("A forecast run: its state, timestamps and, when it failed, why.")]
public sealed record ForecastRunDto(
    [property: Description("Run id.")] long Id,
    [property: Description("Pending, Running, Succeeded or Failed.")] string Status,
    [property: Description("Who asked: user (Run now) or scheduler (the weekly run).")] string TriggeredBy,
    [property: Description("When the run was requested.")] DateTimeOffset RequestedAt,
    [property: Description("When a worker first claimed it; null while pending.")] DateTimeOffset? StartedAt,
    [property: Description("When it succeeded or failed; null while pending or running.")] DateTimeOffset? FinishedAt,
    [property: Description("Times a worker claimed it; above 1 means a worker stopped and another resumed it.")] int Attempts,
    [property: Description("Forecast horizon in weeks.")] int HorizonWeeks,
    [property: Description("Monday of the first forecast week.")] DateOnly FirstWeek,
    [property: Description("Series (hub x demand key) forecast, once it succeeded.")] int? SeriesCount,
    [property: Description("Why it failed, in plain language; null otherwise.")] string? Error);
