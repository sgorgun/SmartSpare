using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting.Features.Models;

/// <summary>
/// Trains and evaluates the forecasting model on Forecasting's copies (STAGE_8_PLAN 3.2, 4; ADR 0034): the rolling-origin
/// backtest of the baselines and the model, one model version per demand class with its results, promotion on the validation
/// origins and the retention of model files. Weekly from Quartz in the single host (Sunday 03:00); <c>--job forecasting.train</c>
/// in the services topology (a Container Apps cron job from stage 10, #85).
/// </summary>
internal sealed class TrainModelsJob(ModelTrainer trainer) : IJob
{
    public const string JobName = "forecasting.train";

    public string Name => JobName;

    public Task RunAsync(CancellationToken cancellationToken) => trainer.TrainAsync(FastTreeSettings.Default, cancellationToken);
}
