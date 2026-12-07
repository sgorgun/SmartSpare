using System.Diagnostics.Metrics;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;

/// <summary>
/// The state of the forecasting pipeline as gauges on the <see cref="ForecastingMetrics.MeterName"/> meter (STAGE_8_PLAN 12, PR
/// 8m), read from <c>forecast.forecast_run</c> and <c>forecast.ml_model_version</c> every <see cref="Interval"/> while the
/// service is awake, and by the forecast-run and training jobs before they exit, so a scale-to-zero service still reports at
/// least once a week:
/// <list type="bullet">
/// <item><c>smartspare.forecast.last_success_age</c>: seconds since the newest succeeded run finished (rule
/// <c>ss-forecast-run-missing</c>: older than 8 days, or no report for 8 days);</item>
/// <item><c>smartspare.forecast.latest_run_failed</c>: 1 when the newest finished run failed, else 0 (rule
/// <c>ss-forecast-run-failed</c>; the next succeeded run clears it);</item>
/// <item><c>smartspare.forecast.promoted_classes</c>: demand classes whose model is active, so the gate promoted it;</item>
/// <item><c>smartspare.forecast.last_training_age</c>: seconds since the newest training.</item>
/// </list>
/// </summary>
internal sealed partial class ForecastingMonitor : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    private readonly IServiceScopeFactory _scopes;
    private readonly TimeProvider _time;
    private readonly ILogger<ForecastingMonitor> _logger;
    private readonly Meter _meter;

    public ForecastingMonitor(IServiceScopeFactory scopes, IMeterFactory meterFactory, TimeProvider time, ILogger<ForecastingMonitor> logger)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        _scopes = scopes;
        _time = time;
        _logger = logger;
        _meter = meterFactory.Create(ForecastingMetrics.MeterName);
        _meter.CreateObservableGauge("smartspare.forecast.last_success_age", () => Gauge(State?.LastSuccessAgeSeconds), unit: "s",
            description: "Seconds since the newest succeeded forecast run finished; the run is weekly (alert after 8 days).");
        _meter.CreateObservableGauge("smartspare.forecast.latest_run_failed", () => Gauge(State?.LatestRunFailedValue), unit: "{run}",
            description: "1 when the newest finished forecast run failed, 0 when it succeeded.");
        _meter.CreateObservableGauge("smartspare.forecast.promoted_classes", () => Gauge(State?.PromotedClasses), unit: "{class}",
            description: "Demand classes whose model is active: the gate promoted its served policy (ADR 0034 amendment 6).");
        _meter.CreateObservableGauge("smartspare.forecast.last_training_age", () => Gauge(State?.LastTrainingAgeSeconds), unit: "s",
            description: "Seconds since the newest model training; the training is weekly.");
    }

    /// <summary>The last reading; null before the first refresh or after a failed one.</summary>
    public PipelineState? State { get; private set; }

    /// <summary>Reads the pipeline's state once; the background loop and the jobs call it.</summary>
    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopes.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<ForecastingDbContext>();
            var row = await db.Database.SqlQueryRaw<PipelineRow>(
                """
                SELECT (SELECT max(finished_at) FROM forecast.forecast_run WHERE status = 'succeeded') AS last_success,
                       coalesce((SELECT status = 'failed' FROM forecast.forecast_run WHERE status IN ('succeeded', 'failed')
                                 ORDER BY finished_at DESC NULLS LAST, id DESC LIMIT 1), false) AS latest_run_failed,
                       (SELECT count(*)::int FROM forecast.ml_model_version WHERE status = 'active') AS promoted_classes,
                       (SELECT max(trained_at) FROM forecast.ml_model_version) AS last_training
                """).SingleAsync(cancellationToken).ConfigureAwait(false);
            State = PipelineState.From(row, _time.GetUtcNow());
            if (State.LatestRunFailed)
            {
                LogLatestRunFailed();
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            State = null;
            LogFailed(ex);
        }
    }

    public override void Dispose()
    {
        _meter.Dispose();
        base.Dispose();
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval, _time);
        do
        {
            await RefreshAsync(stoppingToken).ConfigureAwait(false);
        }
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false));
    }

    private static Measurement<double>[] Gauge(double? value) => value is { } v ? [new Measurement<double>(v)] : [];

    [LoggerMessage(Level = LogLevel.Warning, Message = "The newest finished forecast run failed (forecast.forecast_run); see its reason in GET /api/v1/forecasting/runs")]
    private partial void LogLatestRunFailed();

    [LoggerMessage(Level = LogLevel.Warning, Message = "Could not read the forecasting pipeline's state (forecast.forecast_run, forecast.ml_model_version)")]
    private partial void LogFailed(Exception exception);
}

/// <summary>One reading of <see cref="ForecastingMonitor"/>, snake_case columns as <c>SqlQueryRaw</c> maps them.</summary>
internal sealed record PipelineRow(DateTimeOffset? LastSuccess, bool LatestRunFailed, int PromotedClasses, DateTimeOffset? LastTraining);

/// <summary>The pipeline's state at a moment: ages in seconds (null when nothing happened yet).</summary>
internal sealed record PipelineState(double? LastSuccessAgeSeconds, bool LatestRunFailed, int PromotedClasses, double? LastTrainingAgeSeconds)
{
    /// <summary>The gauge's value: 1 when the newest finished run failed, else 0.</summary>
    public double LatestRunFailedValue => LatestRunFailed ? 1 : 0;

    public static PipelineState From(PipelineRow row, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(row);
        return new PipelineState(Age(row.LastSuccess, now), row.LatestRunFailed, row.PromotedClasses, Age(row.LastTraining, now));
    }

    private static double? Age(DateTimeOffset? at, DateTimeOffset now) => at is { } t ? Math.Max(0, (now - t).TotalSeconds) : null;
}
