using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.LeadTimes;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Runs;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecast run's arithmetic (STAGE_8_PLAN 5.1-5.2): the split of a pooled series to its parts, maintenance added without
/// width, σ and the interval scaled by the share, safety stock and reorder point; and the uncertainty the training stores.
/// </summary>
public sealed class RunPlannerTests
{
    private static readonly IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles =
        new Dictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles>
        {
            [(DemandClass.Smooth, HorizonBand.Weeks1To4)] = new(-2, 1),
        };

    [Fact]
    public void A_pooled_series_splits_its_forecast_interval_and_sigma_by_share_and_maintenance_adds_no_width()
    {
        // Base 10 a week; the band 1-4 errors run from -2 to +1, so the group's interval is 10 - 1 = 9 to 10 + 2 = 12.
        var series = new ServedSeries(1, 100, DemandClass.Smooth, ForecastMethodKind.Ses, true, [10, 10, 10, 10], 4, Quantiles);
        PartInputs[] parts =
        [
            new(100, 0.75, [0, 0, 0, 0], 2, "supplier", null),
            new(101, 0.25, [3, 0, 0, 0], 2, "default", null),
        ];

        var planned = RunPlanner.Plan(series, parts, 0.95, 1);

        var main = planned[0].Weeks[0];
        (main.Base, main.Maintenance, main.Total, main.Lower, main.Upper).ShouldBe((7.5, 0.0, 7.5, 6.75, 9.0));
        var other = planned[1].Weeks[0];
        (other.Base, other.Maintenance, other.Total, other.Lower, other.Upper).ShouldBe((2.5, 3.0, 5.5, 5.25, 6.0), "maintenance shifts both bounds, never the width");
        planned.Sum(p => p.Weeks[1].Base).ShouldBe(10, "the parts' bases sum back to the series'");
        planned[0].Plan.Sigma.ShouldBe(3.0);
        planned[1].Plan.Sigma.ShouldBe(1.0);
        planned.ShouldAllBe(p => p.Plan.Pooled && p.Plan.GroupId == 100 && p.Plan.Method == ForecastMethodKind.Ses);
    }

    [Fact]
    public void Safety_stock_and_the_reorder_point_follow_the_policy_the_lead_time_and_a_planner_s_level()
    {
        var series = new ServedSeries(1, 100, DemandClass.Smooth, ForecastMethodKind.Ses, false, [10, 10, 10, 10], 2, Quantiles);

        var computed = RunPlanner.Plan(series, [new PartInputs(100, 1, [0, 0, 0, 0], 3, "supplier", null)], 0.95, 1).Single().Plan.Figures;
        var planner = RunPlanner.Plan(series, [new PartInputs(100, 1, [0, 0, 0, 0], 3, "supplier", 25)], 0.95, 1).Single().Plan.Figures;

        // SS = z * sigma * sqrt(L + R) = 1.645 * 2 * sqrt(4); ROP = 10 * 3 + SS.
        computed.SafetyStock.ShouldBe(StockPolicy.Z(0.95) * 2 * 2, 1e-9);
        computed.ReorderPoint.ShouldBe(30 + computed.SafetyStock, 1e-9);
        (planner.SafetyStock, planner.SafetyStockSource).ShouldBe((25.0, SafetyStockSource.Planner));
        planner.ReorderPoint.ShouldBe(55, 1e-9);
    }

    [Fact]
    public void A_part_with_maintenance_and_no_history_is_planned_on_its_maintenance_alone()
    {
        var part = RunPlanner.MaintenanceOnly(new PartInputs(7, 1, [2, 0, 1], 1, "none", null), 4, 0.95, 1);

        part.Weeks.Select(w => (w.Base, w.Total, w.Lower, w.Upper)).ShouldBe([(0.0, 2.0, 2.0, 2.0), (0.0, 0.0, 0.0, 0.0), (0.0, 1.0, 1.0, 1.0), (0.0, 0.0, 0.0, 0.0)]);
        (part.Plan.Method, part.Plan.GroupId, part.Plan.Sigma, part.Plan.Figures.SafetyStock).ShouldBe(((ForecastMethodKind?)null, (long?)null, 0.0, 0.0));
        part.Plan.Figures.MaintenanceOverCover.ShouldBe(2, "the maintenance over R + L = 2 weeks");
    }

    [Fact]
    public void The_served_method_forecasts_the_horizon_and_the_model_methods_fall_back_to_tsb_without_a_model()
    {
        double[] history = [0, 2, 0, 2, 0, 2, 0, 2];
        double[] model = [5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5, 5];

        ForecastMethods.Served(ForecastMethodKind.FastTree, history, 4, model).ShouldBe([5, 5, 5, 5]);
        var tsb = ForecastMethods.Forecast(ForecastMethodKind.Tsb, history, 4, BacktestDesign.Weekly.SeasonalPeriod);
        ForecastMethods.Served(ForecastMethodKind.TsbFastTree, history, 4, model).ShouldBe(ForecastMethods.Combine(tsb, [5, 5, 5, 5]));
        ForecastMethods.Served(ForecastMethodKind.FastTree, history, 4, null).ShouldBe(tsb, "never a model forecast without the model");
        ForecastMethods.Served(ForecastMethodKind.Naive, history, 3, null).ShouldBe([2, 2, 2]);
    }

    [Fact]
    public void The_served_uncertainty_is_the_validation_one_step_rmse_floored_at_the_class_median()
    {
        // Alternating 1, 3: naive misses its first step by 2 at every origin; seasonal naive is exact.
        var series = Enumerable.Range(0, 20).Select(t => t % 2 == 0 ? 1.0 : 3.0).ToArray();
        var design = new BacktestDesign([8, 10, 12, 14], 2, 2, 3);
        var backtest = RollingOrigin.Run(series, design, [ForecastMethodKind.Naive, ForecastMethodKind.SeasonalNaive]);
        SeriesResult[] results = [new(1, 1, DemandClass.Smooth, backtest), new(2, 2, DemandClass.Smooth, backtest)];

        var naive = ServingUncertainty.Compute(results, _ => ForecastMethodKind.Naive);
        var mixed = ServingUncertainty.Compute(results, i => i == 0 ? ForecastMethodKind.Naive : ForecastMethodKind.SeasonalNaive);

        naive.Sigma.ShouldAllBe(s => Math.Abs(s - 2) < 1e-12, "one-step errors of 2 on the three validation origins");
        mixed.Sigma[1].ShouldBe(1, "an exact series is floored at its class median (the median of 2 and 0)");
        naive.Quantiles.ShouldContainKey((DemandClass.Smooth, HorizonBand.Weeks1To4));
    }

    [Fact]
    public void A_run_plans_every_part_of_every_series_and_then_the_parts_with_maintenance_and_no_series_at_their_hub()
    {
        RunSeries[] series =
        [
            new(1, 100, DemandClass.Smooth, ForecastMethodKind.Ses, [10, 10, 10, 10], 4, Quantiles, [(100, 0.75), (101, 0.25)]),
            new(2, 100, DemandClass.Smooth, ForecastMethodKind.Ses, [2, 2, 2, 2], 1, Quantiles, [(100, 1)]),
        ];
        var inputs = new RunPlanningInputs(
            new Dictionary<(short WarehouseId, long PartId), double[]> { [(1, 101)] = [3, 0, 0, 0], [(2, 101)] = [0, 5, 0, 0] },
            new Dictionary<(short WarehouseId, long PartId), double> { [(2, 100)] = 25 },
            new Dictionary<long, LeadTime> { [100] = new(14, LeadTimeSource.PrimarySupplier), [101] = new(21, LeadTimeSource.Default) },
            4, 0.95, 1);

        var planned = RunPlanner.PlanRun(series, inputs);

        planned.Select(p => (p.WarehouseId, p.Part.Plan.PartId)).ShouldBe([((short)1, 100L), ((short)1, 101L), ((short)2, 100L), ((short)2, 101L)]);
        planned.Select(p => p.Part.Plan.Pooled).ShouldBe([true, true, false, false], "two parts share the series of hub 1");
        planned.Select(p => p.Part.Plan.LeadTimeWeeks).ShouldBe([2.0, 3.0, 2.0, 3.0]);
        planned.Select(p => p.Part.Plan.LeadTimeSource).ShouldBe(["supplier", "default", "supplier", "default"]);
        planned[1].Part.Weeks[0].Maintenance.ShouldBe(3, "maintenance of a part with a series is added to it, not planned twice");
        planned[2].Part.Plan.Figures.SafetyStock.ShouldBe(25, "the planner's level of that hub only");
        planned[0].Part.Plan.Figures.SafetyStockSource.ShouldBe(SafetyStockSource.Computed);
        planned[3].Part.Plan.Method.ShouldBeNull("hub 2 has no series of part 101, only its maintenance");
        planned[3].Part.Weeks.Sum(w => w.Total).ShouldBe(5);
        inputs.For(1, 999, 1).LeadTimeSource.ShouldBe("none", "an unknown lead time is stated, not guessed");
        var figures = planned[0].Part.Plan.Figures;
        planned[0].Part.Plan.Drivers.ShouldBe(Drivers.Of(figures.BaseOverReview, figures.MaintenanceOverCover, figures.LeadTimeBuffer, figures.SafetyStock));
    }
}
