using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Forecasting.Features.Models;

/// <summary>
/// Trains and evaluates the forecasting model on Forecasting's copies (STAGE_8_PLAN 3.2, 4; ADR 0034): the rolling-origin
/// backtest of the baselines and the model, one model version per demand class with its results, promotion on the validation
/// origins and the retention of model files. Weekly from Quartz in the single host (Sunday 03:00); <c>--job forecasting.train</c>
/// in the services topology (a Container Apps cron job from stage 10, #85). It refreshes the pipeline's gauges before it ends (8m).
/// </summary>
internal sealed class TrainModelsJob(ModelTrainer trainer, ForecastingMonitor monitor) : IJob
{
    public const string JobName = "forecasting.train";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        try
        {
            await trainer.TrainAsync(FastTreeSettings.Chosen, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await monitor.RefreshAsync(CancellationToken.None).ConfigureAwait(false);
        }
    }
}

/// <summary>
/// The hyperparameter search (STAGE_8_PLAN 15.1, PR 8f2b1): 24 seeded trials scored on the validation origins, the chosen set and
/// its learning curve, all stored. Not scheduled: run on demand (<c>--job forecasting.tune</c>), and by the CI job that reports
/// the search at 2,000 SKUs.
/// </summary>
internal sealed class TuneModelsJob(ModelTuner tuner) : IJob
{
    public const string JobName = "forecasting.tune";

    public string Name => JobName;

    public Task RunAsync(CancellationToken cancellationToken) =>
        tuner.SearchAsync(Domain.Forecasting.HyperparameterSearch.DefaultTrials, FastTreeSettings.Default.Seed, cancellationToken);
}
