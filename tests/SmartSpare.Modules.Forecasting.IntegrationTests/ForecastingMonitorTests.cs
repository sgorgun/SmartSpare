using System.Diagnostics.Metrics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecasting pipeline's gauges (STAGE_8_PLAN 12, PR 8m): the monitor reads the newest runs and the active models and
/// publishes them, so Grafana alerts on a failed newest run (<c>ss-forecast-run-failed</c>) and on a weekly run older than 8
/// days (<c>ss-forecast-run-missing</c>).
/// </summary>
[Trait("Category", "Integration")]
[Collection(ForecastingDatabaseGroup.Name)]
public sealed class ForecastingMonitorTests(ForecastingDatabaseFixture database) : IAsyncLifetime
{
    public async ValueTask InitializeAsync() => await database.ExecuteAsync("DELETE FROM forecast.forecast_run");

    public async ValueTask DisposeAsync() => await database.ExecuteAsync("DELETE FROM forecast.forecast_run");

    [Fact]
    public async Task A_failed_newest_run_raises_the_gauge_and_the_next_succeeded_run_clears_it()
    {
        var ct = TestContext.Current.CancellationToken;
        var services = new ServiceCollection().AddMetrics().AddScoped(_ => database.CreateContext()).BuildServiceProvider();
        await using var _ = services;
        using var monitor = new ForecastingMonitor(
            services.GetRequiredService<IServiceScopeFactory>(), services.GetRequiredService<IMeterFactory>(), TimeProvider.System,
            NullLogger<ForecastingMonitor>.Instance);

        await Run("failed", "now() - interval '1 hour'");
        await monitor.RefreshAsync(ct);
        var failed = monitor.State.ShouldNotBeNull();
        (failed.LatestRunFailed, failed.LastSuccessAgeSeconds).ShouldBe((true, (double?)null), "no run has succeeded yet");
        Observed("smartspare.forecast.latest_run_failed").ShouldBe(1);

        await Run("succeeded", "now()");
        await monitor.RefreshAsync(ct);
        var succeeded = monitor.State.ShouldNotBeNull();
        succeeded.LatestRunFailed.ShouldBeFalse("the newest finished run succeeded");
        succeeded.LastSuccessAgeSeconds.ShouldNotBeNull().ShouldBeLessThan(120);
        succeeded.PromotedClasses.ShouldBe(await database.ScalarAsync<int>("SELECT count(*)::int FROM forecast.ml_model_version WHERE status = 'active'"));
        Observed("smartspare.forecast.latest_run_failed").ShouldBe(0);
    }

    private Task Run(string status, string finishedAt) => database.ExecuteAsync(
        $"""
        INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, finished_at, error_message, scope)
        VALUES ('{status}', 12, DATE '2026-12-07', 'scheduler', {finishedAt} - interval '1 minute', {finishedAt},
                {(status == "failed" ? "'test failure'" : "NULL")}, 'all')
        """);

    /// <summary>What an exporter would collect from the gauge right now.</summary>
    private static double? Observed(string instrument)
    {
        double? value = null;
        using var listener = new MeterListener();
        listener.InstrumentPublished = (i, l) =>
        {
            if (i.Meter.Name == ForecastingMetrics.MeterName && i.Name == instrument)
            {
                l.EnableMeasurementEvents(i);
            }
        };
        listener.SetMeasurementEventCallback<double>((_, measurement, _, _) => value = measurement);
        listener.Start();
        listener.RecordObservableInstruments();
        return value;
    }
}
