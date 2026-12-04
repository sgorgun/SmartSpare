namespace SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

/// <summary>A metric of a tracked run; <see cref="Step"/> orders repeated values of one key (for example one per origin).</summary>
internal sealed record TrackedMetric(string Key, double Value, int Step);

/// <summary>A file attached to a tracked run.</summary>
internal sealed record TrackedArtifact(string Path, string ContentType, byte[] Content);

/// <summary>
/// One run for the experiment tracker (STAGE_8_PLAN 15.2): its parameters, tags, metrics and files. The database record of a
/// training (15.7) stays the source of truth; a tracked run only mirrors it.
/// </summary>
internal sealed record TrackedRun(
    string Name,
    DateTimeOffset Started,
    DateTimeOffset Ended,
    IReadOnlyList<KeyValuePair<string, string>> Parameters,
    IReadOnlyList<KeyValuePair<string, string>> Tags,
    IReadOnlyList<TrackedMetric> Metrics,
    IReadOnlyList<TrackedArtifact> Artifacts);

/// <summary>
/// Mirrors a training to an experiment tracker (STAGE_8_PLAN 15.2, ADR 0034 amendment 3). A tracker never fails the training: an
/// unreachable or refusing tracker is logged and the run's id comes back null.
/// </summary>
internal interface IExperimentTracker
{
    /// <summary>Records <paramref name="run"/>; returns the tracker's run id, or null when nothing was recorded.</summary>
    Task<string?> TrackAsync(TrackedRun run, CancellationToken cancellationToken);
}

/// <summary>The tracker where no tracking server is configured (production: the database record is the source of truth).</summary>
internal sealed class NullExperimentTracker : IExperimentTracker
{
    public Task<string?> TrackAsync(TrackedRun run, CancellationToken cancellationToken) => Task.FromResult<string?>(null);
}

/// <summary>Configuration section <c>Forecasting:Tracking</c>: no <see cref="MlflowUrl"/>, no tracking.</summary>
internal sealed class ExperimentTrackingOptions
{
    public const string Section = "Forecasting:Tracking";

    /// <summary>The MLflow tracking server, for example <c>http://localhost:5000/</c> (the AppHost sets it).</summary>
    public Uri? MlflowUrl { get; set; }

    /// <summary>The MLflow experiment the trainings are recorded in; created on first use.</summary>
    public string Experiment { get; set; } = "smartspare-forecasting";
}
