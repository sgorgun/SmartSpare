using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Features.Planning;

/// <summary>
/// Backtests the maintenance projection with and without the attach rate (STAGE_8_PLAN 2.3, 14.3, PR 8g1b2) at the 8 rolling
/// origins of the base and stores the scores in <c>forecast.maintenance_backtest</c>, whatever they are, for the thesis (8l).
/// Not scheduled: run on demand (<c>--job forecasting.maintenance-backtest</c>); it needs Fleet to answer the 8 backtest
/// snapshots, so it fails like <c>forecasting.planning-snapshot</c> when Fleet does not answer in time.
/// </summary>
internal sealed class MaintenanceBacktestJob(MaintenanceBacktester backtester) : IJob
{
    public const string JobName = "forecasting.maintenance-backtest";

    public string Name => JobName;

    public Task RunAsync(CancellationToken cancellationToken) => backtester.RunAsync(cancellationToken);
}
