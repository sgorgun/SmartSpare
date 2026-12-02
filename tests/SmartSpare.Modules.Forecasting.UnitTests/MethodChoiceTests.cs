using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>The evidence of how much of the forecast the ML model serves (STAGE_8_PLAN 15.16).</summary>
public sealed class MethodChoiceTests
{
    private static readonly List<MethodChoice> Choices =
    [
        new(DemandClass.Intermittent, ForecastMethodKind.Tsb, false),
        new(DemandClass.Intermittent, ForecastMethodKind.TsbFastTree, false),
        new(DemandClass.Intermittent, ForecastMethodKind.FastTree, false),
        new(DemandClass.Intermittent, ForecastMethodKind.Tsb, true),
        new(DemandClass.Smooth, ForecastMethodKind.TsbFastTree, true),
        new(DemandClass.Smooth, ForecastMethodKind.Croston, false),
    ];

    [Fact]
    public void The_ml_share_counts_the_model_alone_and_the_combination_per_class_and_in_total()
    {
        var shares = MethodChoices.Shares(Choices);

        shares.Select(s => s.Class).ShouldBe([DemandClass.Smooth, DemandClass.Intermittent, null], "classes in their order, the total last");
        var intermittent = shares.Single(s => s.Class == DemandClass.Intermittent);
        (intermittent.Series, intermittent.ModelAlone, intermittent.Combination, intermittent.Share).ShouldBe((4, 1, 1, 0.5));
        shares.Single(s => s.Class == DemandClass.Smooth).Share.ShouldBe(0.5);
        var total = shares[^1];
        (total.Series, total.ModelAlone + total.Combination).ShouldBe((6, 3));
        total.Share.ShouldBe(0.5);
    }

    [Fact]
    public void A_class_with_fewer_than_thirty_series_is_marked_as_a_small_sample_but_the_total_never_is()
    {
        var shares = MethodChoices.Shares(Choices);

        shares.Where(s => s.Class is not null).ShouldAllBe(s => s.SmallSample);
        shares[^1].SmallSample.ShouldBeFalse();
        MethodChoices.Shares([.. Enumerable.Repeat(new MethodChoice(DemandClass.Lumpy, ForecastMethodKind.Tsb, false), 30)])[0]
            .SmallSample.ShouldBeFalse("30 series are enough");
        MethodChoices.Shares([]).ShouldBeEmpty();
    }

    [Fact]
    public void Counts_give_each_method_its_series_and_the_class_fallbacks_most_chosen_first()
    {
        var counts = MethodChoices.Counts(Choices);

        var intermittent = counts.Where(c => c.Class == DemandClass.Intermittent).ToList();
        intermittent[0].ShouldBe(new MethodChoiceCount(DemandClass.Intermittent, ForecastMethodKind.Tsb, 2, 1, 0.5));
        intermittent.Sum(c => c.Series).ShouldBe(4);
        counts.Where(c => c.Class is null).Sum(c => c.Series).ShouldBe(6, "the total counts every series once");
        MethodChoices.UsesModel(ForecastMethodKind.TsbFastTree).ShouldBeTrue();
        MethodChoices.UsesModel(ForecastMethodKind.Tsb).ShouldBeFalse();
        DemandClassifier.Parse("LUMPY").ShouldBe(DemandClass.Lumpy);
        DemandClassifier.Parse(DemandClassifier.Code(DemandClass.Smooth)).ShouldBe(DemandClass.Smooth);
    }
}
