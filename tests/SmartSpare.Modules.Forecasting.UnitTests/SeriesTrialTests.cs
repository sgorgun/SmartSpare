using FluentValidation.TestHelper;
using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Features.Predictions;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// "Try a series" (STAGE_8_PLAN 15.11 and 15.36, PR 8g2d): a typed-in history is served by the method its class serves, with
/// that policy's interval and, given a lead time, the planning policy's safety stock and reorder point; the model's forecast
/// and the TSB + model mean are beside it for comparison, labelled as not promoted unless the gate promoted the model; the
/// request's limits are stated in plain language.
/// </summary>
public sealed class SeriesTrialTests
{
    private static readonly double[] History = [0, 2, 0, 0, 3, 0, 1, 0, 0, 4, 0, 2, 0, 0, 1, 0];
    private static readonly double[] Model = [.. Enumerable.Repeat(1.5, 12)];

    private static readonly IReadOnlyDictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles> Quantiles =
        new Dictionary<(DemandClass Class, HorizonBand Band), ErrorQuantiles>
        {
            [(DemandClass.Intermittent, HorizonBand.Weeks1To4)] = new(-0.5, 0.25),
        };

    [Fact]
    public void A_class_that_failed_the_gate_serves_its_baseline_and_the_model_is_only_shown_beside_it()
    {
        var demandClass = SeriesTrial.Classify(History);
        var trial = SeriesTrial.Forecast(History, demandClass, new TrialServing(ForecastMethodKind.Tsb, false, 0.8, Quantiles), Model, null, 0.95, 1);

        var tsb = ForecastMethods.Forecast(ForecastMethodKind.Tsb, History, 12, BacktestDesign.Weekly.SeasonalPeriod);
        trial.Weeks.Select(w => w.Forecast).ShouldBe(tsb, "served by TSB, not by the model");
        trial.Weeks.Select(w => w.Week).ShouldBe([.. Enumerable.Range(1, 12)]);
        (trial.Weeks[0].Lower, trial.Weeks[0].Upper).ShouldBe((Math.Max(0, tsb[0] - 0.25), tsb[0] + 0.5), "the policy's interval for weeks 1-4");
        (trial.Weeks[5].Lower, trial.Weeks[5].Upper).ShouldBe((tsb[5], tsb[5]), "no calibration for the band: the forecast itself");
        trial.Model.ShouldBe(Model);
        trial.TsbModelMean.ShouldBe(ForecastMethods.Combine(tsb, Model));
        (trial.Class, trial.Method, trial.Promoted, trial.Plan).ShouldBe((demandClass, ForecastMethodKind.Tsb, false, (PlanFigures?)null));
    }

    [Fact]
    public void A_promoted_model_serves_the_series_and_a_lead_time_gives_the_planning_policy_s_safety_stock_and_reorder_point()
    {
        var trial = SeriesTrial.Forecast(History, DemandClass.Intermittent, new TrialServing(ForecastMethodKind.FastTree, true, 0.8, Quantiles), Model, 2, 0.95, 1);

        trial.Weeks.Select(w => w.Forecast).ShouldBe(Model);
        var figures = trial.Plan.ShouldNotBeNull();
        figures.SafetyStock.ShouldBe(StockPolicy.Z(0.95) * 0.8 * Math.Sqrt(2 + 1), 1e-9, "SS = z x sigma x sqrt(L + R)");
        figures.ReorderPoint.ShouldBe((1.5 * 2) + figures.SafetyStock, 1e-9, "ROP = mean demand x L + SS");
    }

    [Fact]
    public void Without_the_model_there_is_no_comparison_and_a_model_method_never_serves_a_forecast_the_model_did_not_make()
    {
        var trial = SeriesTrial.Forecast(History, DemandClass.Intermittent, new TrialServing(ForecastMethodKind.TsbFastTree, true, 0.8, Quantiles), null, null, 0.95, 1);

        trial.Weeks.Select(w => w.Forecast).ShouldBe(ForecastMethods.Forecast(ForecastMethodKind.Tsb, History, 12, BacktestDesign.Weekly.SeasonalPeriod));
        (trial.Model, trial.TsbModelMean).ShouldBe(((IReadOnlyList<double>?)null, (IReadOnlyList<double>?)null));
    }

    [Theory]
    [InlineData(new double[0])]
    [InlineData(new double[] { 0, 0, 0 })]
    [InlineData(new double[] { 1, -1 })]
    [InlineData(new double[] { 1, double.NaN })]
    public void A_history_outside_the_limits_is_refused(double[] history) =>
        Should.Throw<ArgumentException>(() => SeriesTrial.Forecast(history, DemandClass.Lumpy, new TrialServing(ForecastMethodKind.Tsb, false, 0, Quantiles), null, null, 0.95, 1));

    [Fact]
    public void The_answer_labels_the_comparison_dates_the_weeks_and_states_what_a_typed_in_series_cannot_tell_the_model()
    {
        var trial = SeriesTrial.Forecast(History, DemandClass.Intermittent, new TrialServing(ForecastMethodKind.Tsb, false, 0.8, Quantiles), Model, 2, 0.95, 1);
        var window = TrainingWindow.EndingBefore(new DateTimeOffset(2026, 12, 9, 10, 0, 0, TimeSpan.Zero), History.Length);

        var result = TrySeriesHandler.Map(trial, window, 41, "KLP", null, 2, 0.950m, 1);

        result.Weeks[0].WeekStart.ShouldBe(new DateOnly(2026, 12, 7), "week 1 is the current week");
        result.Weeks[11].WeekStart.ShouldBe(new DateOnly(2027, 2, 22));
        (result.Method, result.DemandClass).ShouldBe(("tsb", "Intermittent"));
        result.ServedBy.ShouldContain("best baseline");
        var comparison = result.Comparison.ShouldNotBeNull();
        (comparison.Label, comparison.Promoted, comparison.ModelVersionId).ShouldBe(("not promoted by the gate — for comparison", false, 41));
        comparison.Model.ShouldAllBe(m => m == 1.5m);
        result.Plan.ShouldNotBeNull().ServiceLevel.ShouldBe(0.950m);
        result.Limitations.ShouldContain(l => l.Contains("No category was given", StringComparison.Ordinal));
        result.Limitations.ShouldNotContain(l => l.Contains("No hub was given", StringComparison.Ordinal));

        var promoted = SeriesTrial.Forecast(History, DemandClass.Intermittent, new TrialServing(ForecastMethodKind.FastTree, true, 0.8, Quantiles), Model, null, 0.95, 1);
        var promotedResult = TrySeriesHandler.Map(promoted, window, 41, null, null, null, 0.950m, 1);
        (promotedResult.Comparison!.Label, promotedResult.Comparison.Promoted, promotedResult.Plan).ShouldBe(("promoted by the gate", true, (PredictionPlan?)null));
        promotedResult.Method.ShouldBe("fasttree");
    }

    [Fact]
    public void The_request_s_limits_are_stated_in_plain_language()
    {
        var validator = new PredictionRequestValidator();

        validator.TestValidate(new PredictionRequest([0, 1.5m, 0], "KLP", "FILTER", 2.5m)).ShouldNotHaveAnyValidationErrors();
        validator.TestValidate(new PredictionRequest([])).ShouldHaveValidationErrorFor(r => r.Weeks).WithErrorMessage("The history is 1 to 260 weeks (five years); send the most recent weeks if you have more.");
        validator.TestValidate(new PredictionRequest([.. Enumerable.Repeat(1m, 261)])).ShouldHaveValidationErrorFor(r => r.Weeks);
        validator.TestValidate(new PredictionRequest([0, 0])).ShouldHaveValidationErrorFor(r => r.Weeks)
            .WithErrorMessage("At least one week needs demand above zero: a series without demand has nothing to forecast.");
        validator.TestValidate(new PredictionRequest([1, -2])).ShouldHaveValidationErrorFor("Weeks[1]")
            .WithErrorMessage("Each week's demand is a quantity from 0 to 1,000,000; a negative quantity is not demand.");
        validator.TestValidate(new PredictionRequest([1.0001m])).ShouldHaveValidationErrorFor("Weeks[0]").WithErrorMessage("Each week's demand has at most three decimals.");
        validator.TestValidate(new PredictionRequest([1], LeadTimeWeeks: 53)).ShouldHaveValidationErrorFor(r => r.LeadTimeWeeks).WithErrorMessage("The lead time is 0 to 52 weeks.");
        validator.TestValidate(new PredictionRequest([1], Hub: new string('K', 11))).ShouldHaveValidationErrorFor(r => r.Hub);
    }
}
