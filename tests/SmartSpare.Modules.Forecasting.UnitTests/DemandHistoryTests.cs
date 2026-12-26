using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The history on the series page (#662): a week without demand is a zero, not a gap.</summary>
public sealed class DemandHistoryTests
{
    private static readonly DateOnly Until = new(2026, 12, 21);

    private static DateOnly Week(int before) => Until.AddDays(-7 * before);

    [Fact]
    public void The_weeks_without_demand_between_and_after_the_known_ones_are_zero_up_to_the_forecast()
    {
        var weeks = DemandHistory.EveryWeek([new(Week(5), 2, 0), new(Week(3), 0, 4)], Week(5), Week(52), Until);

        weeks.ShouldBe([new(Week(5), 2, 0), new(Week(4), 0, 0), new(Week(3), 0, 4), new(Week(2), 0, 0), new(Week(1), 0, 0)]);
    }

    [Fact]
    public void A_history_that_began_before_the_window_fills_the_whole_window()
    {
        var weeks = DemandHistory.EveryWeek([new(Week(1), 1, 0)], Week(80), Week(52), Until);

        weeks.Count.ShouldBe(52);
        weeks[0].ShouldBe(new DemandWeek(Week(52), 0, 0));
        weeks[^1].ShouldBe(new DemandWeek(Week(1), 1, 0));
    }

    [Fact]
    public void Without_a_known_week_before_the_forecast_there_is_no_history()
    {
        DemandHistory.EveryWeek([], null, Week(52), Until).ShouldBeEmpty();
        DemandHistory.EveryWeek([], Until, Week(52), Until).ShouldBeEmpty("demand of the unfinished week only");
    }
}
