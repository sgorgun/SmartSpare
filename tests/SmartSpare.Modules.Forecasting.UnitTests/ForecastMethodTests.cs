using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Demand classification and the eight baselines of STAGE_8_PLAN 3.1 on hand-computed series, including all-zero, a single
/// demand and leading zeros. Croston and SBA follow Syntetos &amp; Boylan (2005), TSB Teunter, Syntetos &amp; Babai (2011).
/// </summary>
public sealed class ForecastMethodTests
{
    [Fact]
    public void A_series_without_demand_has_no_class()
    {
        var profile = DemandClassifier.Classify([0, 0, 0]);

        profile.Class.ShouldBeNull();
        profile.NonZeroPeriods.ShouldBe(0);
    }

    [Fact]
    public void Periods_count_from_the_first_demand_and_equal_sizes_are_intermittent()
    {
        // First demand at period 2: 4 periods, 2 with demand, ADI 2.0; equal sizes, CV² 0.
        var profile = DemandClassifier.Classify([0, 0, 5, 0, 5, 0]);

        profile.ShouldBe(new DemandProfile(4, 2, 2.0, 0.0, DemandClass.Intermittent));
    }

    [Fact]
    public void Cv2_is_the_squared_coefficient_of_variation_of_the_sizes_rounded_to_three_decimals()
    {
        // Sizes 3, 5, 3, 5: mean 4, population variance 1, CV² 0.0625 -> 0.063 (rounded away from zero, as PostgreSQL).
        DemandClassifier.Classify([3, 5, 3, 5]).ShouldBe(new DemandProfile(4, 4, 1.0, 0.063, DemandClass.Smooth));
        // Sizes 1 and 10: mean 5.5, variance 20.25, CV² 0.669.
        DemandClassifier.Classify([1, 10]).Class.ShouldBe(DemandClass.Erratic);
    }

    [Theory]
    [InlineData(1.319, 0.489, "SMOOTH")]
    [InlineData(1.0, 0.49, "ERRATIC")]
    [InlineData(1.32, 0.0, "INTERMITTENT")]
    [InlineData(1.32, 0.49, "LUMPY")]
    public void The_cut_offs_are_those_of_ref_demand_class_with_inclusive_lower_bounds(double adi, double cv2, string code) =>
        DemandClassifier.Code(DemandClassifier.Of(adi, cv2)).ShouldBe(code);

    [Fact]
    public void Zero_naive_and_the_moving_average_forecast_flat()
    {
        double[] history = [1, 2, 3, 6];

        ForecastMethods.Forecast(ForecastMethodKind.Zero, history, 3).ShouldBe([0, 0, 0]);
        ForecastMethods.Forecast(ForecastMethodKind.Naive, history, 2).ShouldBe([6, 6]);
        ForecastMethods.Forecast(ForecastMethodKind.Ma3, history, 1)[0].ShouldBe(11.0 / 3, 1e-12);
        ForecastMethods.MovingAverage([4], 3).ShouldBe(4);
        ForecastMethods.Forecast(ForecastMethodKind.Ma3, [], 1).ShouldBe([0]);
    }

    [Fact]
    public void Seasonal_naive_repeats_the_last_season_and_falls_back_to_naive_on_a_short_history()
    {
        ForecastMethods.SeasonalNaive([1, 2, 3, 4, 5, 6, 7, 8], 6, 4).ShouldBe([5, 6, 7, 8, 5, 6]);
        ForecastMethods.SeasonalNaive([1, 2, 3], 2, 4).ShouldBe([3, 3]);
    }

    [Fact]
    public void Ses_smooths_from_the_first_period_and_chooses_its_alpha_on_the_grid()
    {
        // Level 2 -> 2 + 0.5 * (4 - 2) = 3 -> 3 + 0.5 * (6 - 3) = 4.5.
        ForecastMethods.Ses([2, 4, 6], 0.5).ShouldBe(4.5);
        ForecastMethods.BestSesAlpha([5, 5, 5, 5]).ShouldBe(0.05, "no error anywhere: the smallest alpha wins the tie");
        double[] noisy = [0, 10, 0, 10, 0, 10];
        var chosen = ForecastMethods.BestSesAlpha(noisy);
        ForecastMethods.SesGrid.ShouldAllBe(alpha => OneStepError(noisy, chosen) <= OneStepError(noisy, alpha) + 1e-9,
            "the chosen alpha has the lowest in-sample one-step error of the grid");
        ForecastMethods.BestSesAlpha([1, 2, 3, 4, 5, 6, 7, 8]).ShouldBe(0.5, "a trend is followed as fast as the grid allows");
    }

    [Fact]
    public void Croston_smooths_size_and_interval_from_the_first_demand_and_sba_corrects_its_bias()
    {
        // Demand 6 after 3 periods: z = 6, p = 3. Demand 4 after 2: z = 6 + 0.1 * (4 - 6) = 5.8, p = 3 + 0.1 * (2 - 3) = 2.9.
        double[] history = [0, 0, 6, 0, 4];

        ForecastMethods.Croston(history, 0.1).ShouldBe(2.0, 1e-12);
        ForecastMethods.Forecast(ForecastMethodKind.Sba, history, 1)[0].ShouldBe(2.0 * 0.95, 1e-12);
        ForecastMethods.Croston([0, 0, 0], 0.1).ShouldBe(0);
        ForecastMethods.Croston([0, 0, 3], 0.1).ShouldBe(1.0, 1e-12, "a single demand: its size over the periods up to it");
    }

    [Fact]
    public void Tsb_decays_the_demand_probability_every_period_without_demand()
    {
        // First demand at period 1: size 4, probability 1/2; two empty periods: 0.5 -> 0.45 -> 0.405; forecast 0.405 * 4.
        ForecastMethods.Tsb([0, 4, 0, 0], 0.1, 0.1).ShouldBe(1.62, 1e-12);
        ForecastMethods.Tsb([0, 0], 0.1, 0.1).ShouldBe(0);
    }

    [Fact]
    public void Every_baseline_forecasts_the_whole_horizon_without_negative_values()
    {
        double[] history = [0, 0, 3, 0, 0, 0, 7, 0, 1, 0, 0, 2];

        foreach (var method in ForecastMethods.Baselines)
        {
            var forecast = ForecastMethods.Forecast(method, history, 12, 4);
            forecast.Length.ShouldBe(12, method.ToString());
            forecast.ShouldAllBe(f => f >= 0);
        }

        Should.Throw<ArgumentOutOfRangeException>(() => ForecastMethods.Forecast(ForecastMethodKind.FastTree, history, 1));
    }

    /// <summary>The in-sample one-step squared error of SES, computed independently of the implementation's grid search.</summary>
    private static double OneStepError(double[] history, double alpha)
    {
        var error = 0.0;
        for (var t = 1; t < history.Length; t++)
        {
            var e = history[t] - ForecastMethods.Ses(history[..t], alpha);
            error += e * e;
        }

        return error;
    }
}
