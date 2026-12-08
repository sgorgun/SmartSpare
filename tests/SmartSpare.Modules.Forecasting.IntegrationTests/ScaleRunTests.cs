using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;
using SmartSpare.Modules.Forecasting.Infrastructure.Tracking;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// NFR02 at 20,000 SKUs (#488, STAGE_9_PLAN 2): the time and peak memory of one forecast run on the demo dataset at 20,000 SKUs,
/// with the chosen settings and no model or configuration change. Run only by <c>tools/ml_backtest.sh</c> with
/// <c>CATEGORY=ScaleRun</c>, from the manual CI input <c>scale_20000</c>; a measurement, never a recorded figure.
/// The script starts each step in its own <c>dotnet test</c> process, so the run's peak memory is not the training's:
/// <list type="number">
/// <item><see cref="Training_at_scale_as_the_weekly_job_does"/>: <c>TrainAsync(FastTreeSettings.Chosen)</c>, exactly what
/// <c>forecasting.train</c> runs, timed, with the process's peak working set;</item>
/// <item><see cref="ForecastRun_at_scale_is_timed_per_phase"/>: one forecast run on what that training decided, timed per phase
/// as every run is, with the process's peak working set before and after the run.</item>
/// </list>
/// </summary>
[Trait("Category", "ScaleRun")]
public sealed class ScaleRunTests
{
    /// <summary>The NFR02 budget of one forecast run at 20,000 SKUs (BA NFR02); reported, not asserted: this is a measurement.</summary>
    private static readonly TimeSpan RunBudget = TimeSpan.FromSeconds(60);

    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    [Fact]
    public async Task Training_at_scale_as_the_weekly_job_does()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the manual 20,000-SKU CI job (tools/ml_backtest.sh, CATEGORY=ScaleRun).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            new NullExperimentTracker(), TimeProvider.System, NullLogger<ModelTrainer>.Instance);
        var outcome = await trainer.TrainAsync(FastTreeSettings.Chosen, ct);

        var peak = PeakWorkingSetMb();
        var training = new TrainingMeasurement(outcome.SeriesCount, outcome.Classes.Count, outcome.Duration.TotalMinutes, peak,
            Environment.ProcessorCount, outcome.Policy.Classes.Count(c => c.Passed));
        await File.WriteAllTextAsync(Path.Combine(output, "scale-training.json"), JsonSerializer.Serialize(training, Indented), ct);
        var md = new StringBuilder("\n### Training at 20,000 SKUs (as the weekly job)\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"{training.Series} series, {training.Classes} demand classes, {training.ClassesPassingGate} passing the gate; **{training.Minutes:0.0} min**, peak working set **{training.PeakWorkingSetMb:0} MB** ({training.Processors} processors).\n");
        await File.AppendAllTextAsync(Path.Combine(output, "scale.md"), md.ToString(), ct);

        outcome.SeriesCount.ShouldBeGreaterThan(10_000, "the demo dataset at 20,000 SKUs gives well over 10,000 hub x group series");
    }

    [Fact]
    public async Task ForecastRun_at_scale_is_timed_per_phase()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the manual 20,000-SKU CI job (tools/ml_backtest.sh, CATEGORY=ScaleRun).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var now = TimeProvider.System.GetUtcNow();
        var runId = await NewRunAsync(context, now, ct);
        var metrics = new ForecastingMetrics(new ServiceCollection().AddMetrics().BuildServiceProvider().GetRequiredService<System.Diagnostics.Metrics.IMeterFactory>());
        var computation = new ForecastComputation(context, new DatabaseModelStore(context), new LeadTimes(context), metrics, NullLogger<ForecastComputation>.Instance);

        // The process's peak before the run (the test host, EF's model and the connection), then the peak the run reached.
        GC.Collect();
        var before = PeakWorkingSetMb();
        var allocatedBefore = GC.GetTotalAllocatedBytes(precise: true);
        var wall = Stopwatch.StartNew();
        var computed = await computation.ComputeAsync(runId, null, now, ct);
        wall.Stop();
        var peak = PeakWorkingSetMb();
        var allocatedMb = (GC.GetTotalAllocatedBytes(precise: true) - allocatedBefore) / 1024d / 1024d;

        var t = computed.Timings;
        var run = new RunMeasurement(computed.SeriesCount, computed.PartCount, computed.ModelServed, computed.Skipped, computed.ModelUnavailable,
            t.ReadMs, t.FeaturesMs, t.InferenceMs, t.PlanMs, t.WriteMs, t.TotalMs, wall.Elapsed.TotalMilliseconds, before, peak, allocatedMb,
            Environment.ProcessorCount, t.TotalMs <= RunBudget.TotalMilliseconds);
        await File.WriteAllTextAsync(Path.Combine(output, "scale-run.json"), JsonSerializer.Serialize(run, Indented), ct);
        var md = new StringBuilder("\n### Forecast run at 20,000 SKUs (NFR02, #488)\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"{run.Series} series, {run.Parts} hub x part plans, {run.ModelServed} served by the model, {run.Skipped} skipped by the input check{(run.ModelUnavailable ? ", model unavailable" : string.Empty)}.\n\n");
        md.Append("| Read | Features | Inference | Plan | Write | Total | Budget 60 s |\n|---:|---:|---:|---:|---:|---:|---|\n");
        md.Append(CultureInfo.InvariantCulture,
            $"| {t.ReadMs:0} ms | {t.FeaturesMs:0} ms | {t.InferenceMs:0} ms | {t.PlanMs:0} ms | {t.WriteMs:0} ms | **{t.TotalMs / 1000:0.00} s** | {(run.WithinBudget ? "met" : "not met")} |\n\n");
        md.Append(CultureInfo.InvariantCulture,
            $"Peak working set of the process: **{run.PeakWorkingSetMb:0} MB** after the run, {run.PeakBeforeMb:0} MB before it; {run.AllocatedMb:0} MB allocated during the run; {run.Processors} processors.\n");
        await File.AppendAllTextAsync(Path.Combine(output, "scale.md"), md.ToString(), ct);

        computed.SeriesCount.ShouldBeGreaterThan(10_000, "the run forecasts the series of the demo dataset at 20,000 SKUs");
    }

    /// <summary>The process's peak working set (VmHWM on Linux), in MB.</summary>
    private static double PeakWorkingSetMb()
    {
        using var process = Process.GetCurrentProcess();
        process.Refresh();
        return process.PeakWorkingSet64 / 1024d / 1024d;
    }

    private static async Task<long> NewRunAsync(ForecastingDbContext context, DateTimeOffset now, CancellationToken ct)
    {
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)).AddDays(7);
        return (await context.Database.SqlQueryRaw<long>(
                """
                INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, lease_owner, lease_expires_at, attempts)
                VALUES ('running', 12, {0}, 'scheduler', now(), 'test', now() + interval '1 hour', 1) RETURNING id AS "Value"
                """, monday).ToListAsync(ct)).Single();
    }

    private sealed record TrainingMeasurement(int Series, int Classes, double Minutes, double PeakWorkingSetMb, int Processors, int ClassesPassingGate);

    private sealed record RunMeasurement(
        int Series, int Parts, int ModelServed, int Skipped, bool ModelUnavailable,
        double ReadMs, double FeaturesMs, double InferenceMs, double PlanMs, double WriteMs, double TotalMs, double WallMs,
        double PeakBeforeMb, double PeakWorkingSetMb, double AllocatedMb, int Processors, bool WithinBudget);
}
