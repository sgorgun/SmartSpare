using System.Threading.Channels;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Runs;

/// <summary>
/// Starts the execution of requested forecast runs (ADR 0035): a request signals it, and it runs the job
/// <c>forecasting.run-pending</c> through <see cref="JobRunner"/>, so the run gets the job's scope, the system user and the jobs
/// login (F10). It also runs when the host starts, which resumes a run whose worker stopped, and once more when that worker's
/// lease has run out: in a rolling update (a redeploy, a restart, a configuration change) the new replica starts while the old
/// one still holds the run's lease, so the first pass must skip it (found by the fault-tolerance test, plan 12.1 F21). Like
/// the outbox dispatcher it works while the single host or the Forecasting service is awake; it never creates a run by itself.
/// </summary>
internal sealed partial class ForecastRunTrigger(
    IServiceProvider services, IConfiguration configuration, TimeProvider time, ILogger<ForecastRunTrigger> logger) : BackgroundService
{
    /// <summary>When the second pass runs after the start: a stopped worker's lease has expired by then.</summary>
    public static readonly TimeSpan ResumeAfter = ForecastRunStore.Lease + TimeSpan.FromSeconds(30);

    private int _passes;

    /// <summary>Passes run so far; tests watch it.</summary>
    public int Passes => Volatile.Read(ref _passes);

    private readonly Channel<bool> _signals = Channel.CreateBounded<bool>(new BoundedChannelOptions(1) { FullMode = BoundedChannelFullMode.DropWrite });

    /// <summary>Asks for the waiting runs to be executed; repeated signals before the next pass collapse into one.</summary>
    public void Signal() => _signals.Writer.TryWrite(true);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (string.IsNullOrEmpty(configuration.GetConnectionString(PersistenceRegistration.ConnectionStringName)))
        {
            return;   // a host without a database (some tests) has no runs to execute
        }

        Signal();
        _ = SignalAfterAsync(ResumeAfter, stoppingToken);
        while (await _signals.Reader.WaitToReadAsync(stoppingToken).ConfigureAwait(false))
        {
            _signals.Reader.TryRead(out _);
            var exitCode = await JobRunner.RunAsync(services, RunPendingJobName, stoppingToken).ConfigureAwait(false);
            Interlocked.Increment(ref _passes);
            if (exitCode != JobRunner.Succeeded)
            {
                LogPassFailed(exitCode);
            }
        }
    }

    private async Task SignalAfterAsync(TimeSpan delay, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(delay, time, stoppingToken).ConfigureAwait(false);
            Signal();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The host is stopping.
        }
    }

    /// <summary>Features.Runs.RunPendingJob.JobName, kept here so Infrastructure does not reference Features.</summary>
    internal const string RunPendingJobName = "forecasting.run-pending";

    [LoggerMessage(Level = LogLevel.Warning, Message = "The pass over the waiting forecast runs ended with exit code {ExitCode}; the job's log has the reason.")]
    private partial void LogPassFailed(int exitCode);
}
