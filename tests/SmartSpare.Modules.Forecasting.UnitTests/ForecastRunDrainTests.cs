using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Features.Runs;

namespace SmartSpare.Modules.Forecasting;

/// <summary>A job that runs a forecast fails when a run it executed ended Failed (STAGE_8_PLAN 15.41 item 4).</summary>
public sealed class ForecastRunDrainTests
{
    [Fact]
    public void A_pass_without_failed_runs_lets_the_job_succeed()
    {
        new ForecastRunDrain(0, []).FailureMessage.ShouldBeNull("no run waited");
        var succeeded = new ForecastRunDrain(2, []);
        succeeded.FailureMessage.ShouldBeNull();
        Should.NotThrow(() => ForecastRunFailedException.ThrowIfFailed(succeeded));
    }

    [Fact]
    public void One_failed_run_fails_the_job_with_the_planners_error()
    {
        var drain = new ForecastRunDrain(1, [new FailedRun(42, "Inventory or Fleet did not answer the planning snapshot within 10 minutes.")]);

        drain.FailureMessage.ShouldBe("Forecast run 42 ended Failed: Inventory or Fleet did not answer the planning snapshot within 10 minutes.");
        Should.Throw<ForecastRunFailedException>(() => ForecastRunFailedException.ThrowIfFailed(drain)).Message.ShouldBe(drain.FailureMessage);
    }

    [Fact]
    public void Several_failed_runs_are_all_named()
    {
        var drain = new ForecastRunDrain(3, [new FailedRun(7, "first"), new FailedRun(9, "second")]);

        drain.FailureMessage.ShouldBe("2 of 3 forecast runs ended Failed: run 7: first; run 9: second");
    }
}
