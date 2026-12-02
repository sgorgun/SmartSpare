using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The interval and σ (STAGE_8_PLAN 5.1), safety stock, reorder point and the NFR08 decomposition (5.2), and pooling by the
/// demand key (4.1), on hand-computed figures.
/// </summary>
public sealed class PlanningMathTests
{
    [Fact]
    public void Quantiles_interpolate_between_closest_ranks()
    {
        double[] sorted = [1, 2, 3, 4, 5];

        ForecastUncertainty.Quantile(sorted, 0.1).ShouldBe(1.4, 1e-12);
        ForecastUncertainty.Quantile(sorted, 0.9).ShouldBe(4.6, 1e-12);
        ForecastUncertainty.Median([4, 1, 3, 2]).ShouldBe(2.5);
        ForecastUncertainty.Median([]).ShouldBe(0);
    }

    [Theory]
    [InlineData(1, "Weeks1To4")]
    [InlineData(4, "Weeks1To4")]
    [InlineData(5, "Weeks5To8")]
    [InlineData(12, "Weeks9To12")]
    public void Steps_fall_into_three_horizon_bands(int step, string band) => ForecastUncertainty.BandOf(step).ToString().ShouldBe(band);

    [Fact]
    public void The_interval_comes_from_the_backtest_errors_of_the_class_and_band_and_never_goes_below_zero()
    {
        var errors = Enumerable.Range(0, 11).Select(i => new BacktestError(DemandClass.Lumpy, 1, i - 5.0)).ToList();
        var quantiles = ForecastUncertainty.Calibrate(errors);
        quantiles[(DemandClass.Lumpy, HorizonBand.Weeks1To4)].ShouldBe(new ErrorQuantiles(-4, 4));

        var interval = ForecastUncertainty.Interval([10, 2], DemandClass.Lumpy, quantiles);

        interval[0].ShouldBe(new IntervalForecast(10, 6, 14), "forecast - q90 to forecast - q10");
        interval[1].ShouldBe(new IntervalForecast(2, 0, 6), "floored at zero");
        ForecastUncertainty.Interval([5], DemandClass.Smooth, quantiles)[0].ShouldBe(new IntervalForecast(5, 5, 5), "no calibration, no width");
    }

    [Fact]
    public void Sigma_is_the_one_step_rmse_never_below_the_class_median()
    {
        ForecastUncertainty.Sigma([3, 4], 1).ShouldBe(Math.Sqrt(12.5), 1e-12);
        ForecastUncertainty.Sigma([3, 4], 5).ShouldBe(5, "a sparse series is not given false certainty");
        ForecastUncertainty.Sigma([], 2).ShouldBe(2);
    }

    [Theory]
    [InlineData(0.95, 1.644854)]
    [InlineData(0.90, 1.281552)]
    [InlineData(0.99, 2.326348)]
    [InlineData(0.995, 2.575829)]
    public void Z_is_the_standard_normal_quantile_of_the_service_level(double level, double z) => StockPolicy.Z(level).ShouldBe(z, 1e-6);

    [Fact]
    public void A_service_level_outside_half_to_one_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => StockPolicy.Z(0.5));
        Should.Throw<ArgumentOutOfRangeException>(() => StockPolicy.Z(1));
    }

    [Fact]
    public void Safety_stock_reorder_point_and_the_four_drivers_follow_the_plan()
    {
        // Base 10 a week, maintenance 4 in week 3, σ 3, L 2, R 1, 95 %.
        var plan = StockPolicy.Plan(new PlanInputs(
            [.. Enumerable.Repeat(10.0, 12)], [0, 0, 4, 0, 0, 0, 0, 0, 0, 0, 0, 0], 3, 2, 1, 0.95, null));

        var safety = 1.644854 * 3 * Math.Sqrt(3);
        plan.SafetyStock.ShouldBe(safety, 1e-4);
        plan.SafetyStockSource.ShouldBe(SafetyStockSource.Computed);
        plan.BaseOverReview.ShouldBe(10, "(a) base over R");
        plan.MaintenanceOverCover.ShouldBe(4, "(b) maintenance over R + L");
        plan.LeadTimeBuffer.ShouldBe(20, "(c) base over L, after R");
        plan.MeanWeeklyDemand.ShouldBe(10, "no maintenance falls in the first L weeks");
        plan.ReorderPoint.ShouldBe(20 + safety, 1e-4);
        plan.Requirement.ShouldBe(10 + 4 + 20 + safety, 1e-4);
    }

    [Fact]
    public void A_planners_level_replaces_the_computed_safety_stock()
    {
        var plan = StockPolicy.Plan(new PlanInputs([.. Enumerable.Repeat(10.0, 12)], [.. Enumerable.Repeat(0.0, 12)], 3, 2, 1, 0.95, 15));

        plan.SafetyStock.ShouldBe(15);
        plan.SafetyStockSource.ShouldBe(SafetyStockSource.Planner);
        plan.ReorderPoint.ShouldBe(35);
    }

    [Fact]
    public void Without_a_review_period_the_formulas_are_those_of_stage_7()
    {
        var plan = StockPolicy.Plan(new PlanInputs([.. Enumerable.Repeat(10.0, 12)], [.. Enumerable.Repeat(0.0, 12)], 3, 4, 0, 0.95, null));

        plan.SafetyStock.ShouldBe(1.644854 * 3 * 2, 1e-4);
        plan.ReorderPoint.ShouldBe(40 + plan.SafetyStock, 1e-9);
    }

    [Fact]
    public void A_fractional_lead_time_takes_the_same_fraction_of_the_next_week()
    {
        StockPolicy.Sum([10, 10, 20], 1, 1.5).ShouldBe(20, "week 2 whole and half of week 3");
        StockPolicy.Sum([10, 10], 0, 5).ShouldBe(20, "past the horizon there is nothing more");
    }

    [Fact]
    public void Pooling_sums_the_members_and_splits_back_by_their_recent_shares()
    {
        MemberSeries[] members = [new(1, [1, 2, 3]), new(2, [3, 2, 1])];

        Pooling.Pool(members).ShouldBe([4, 4, 4]);
        var shares = Pooling.Shares(members, stockedPartId: 2);
        shares[1].ShouldBe(0.5);
        var split = Pooling.Split([8, 4], shares);
        (split[1][0] + split[2][0]).ShouldBe(8, "the members' forecasts sum back to the group's");
        Should.Throw<ArgumentException>(() => Pooling.Pool([new(1, [1]), new(2, [1, 2])]));
    }

    [Fact]
    public void Without_recent_demand_the_stocked_member_takes_the_group_forecast()
    {
        var shares = Pooling.Shares([new(1, [0, 0]), new(2, [0, 0])], stockedPartId: 2);

        shares[2].ShouldBe(1);
        shares[1].ShouldBe(0);
    }

    [Fact]
    public void A_group_is_pooled_only_where_pooling_won_its_validation()
    {
        Pooling.ShouldPool(0.8, [0.9, 1.1]).ShouldBeTrue();
        Pooling.ShouldPool(1.2, [0.9, 1.1]).ShouldBeFalse();
        Pooling.ShouldPool(null, [0.9]).ShouldBeFalse();
        Pooling.ShouldPool(0.5, [null]).ShouldBeFalse();
    }
}
