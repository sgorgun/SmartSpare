using SmartSpare.Modules.Forecasting.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The pipeline state behind the forecasting gauges (PR 8m): ages in seconds, none before the first run or training.</summary>
public sealed class PipelineStateTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Ages_are_the_seconds_since_the_newest_success_and_training()
    {
        var state = PipelineState.From(new PipelineRow(Now.AddDays(-8).AddHours(-1), false, 2, Now.AddDays(-1)), Now);

        state.LastSuccessAgeSeconds.ShouldBe(TimeSpan.FromHours((8 * 24) + 1).TotalSeconds, "older than the 8 days the missing-run alert allows");
        state.LastTrainingAgeSeconds.ShouldBe(86_400);
        (state.PromotedClasses, state.LatestRunFailedValue).ShouldBe((2, 0d));
    }

    [Fact]
    public void Before_any_run_or_training_the_ages_are_unknown_and_a_failed_run_reads_one()
    {
        var state = PipelineState.From(new PipelineRow(null, true, 0, null), Now);

        (state.LastSuccessAgeSeconds, state.LastTrainingAgeSeconds, state.LatestRunFailedValue).ShouldBe(((double?)null, (double?)null, 1d));
    }

    [Fact]
    public void A_timestamp_ahead_of_the_clock_reads_as_age_zero()
    {
        PipelineState.From(new PipelineRow(Now.AddSeconds(5), false, 0, Now.AddSeconds(5)), Now).LastSuccessAgeSeconds.ShouldBe(0);
    }
}
