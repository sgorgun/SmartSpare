using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The forecast run's input check (STAGE_8_PLAN 15.8): each invalid or unknown input skips its series with a code, one bad series
/// never affects another, and a valid series passes untouched.
/// </summary>
public sealed class RunInputCheckTests
{
    private static readonly HashSet<short> Hubs = [1, 2];
    private static readonly HashSet<long> Parts = [100, 101, 200];

    [Fact]
    public void A_valid_series_passes_and_each_invalid_input_skips_its_series_with_its_code()
    {
        List<RunSeriesInput> series =
        [
            new(1, 100, [0, 2, 0, 1], [100, 101]),          // 0: valid, pooled
            new(1, 200, [0, -1, 3, 0], [200]),              // 1: negative week
            new(2, 200, [0, double.NaN, 3, 0], [200]),      // 2: missing week
            new(2, 100, [0, 0, 0, 0], [100]),               // 3: no demand
            new(9, 100, [1, 0, 1, 0], [100]),               // 4: hub unknown
            new(2, 101, [1, 0, 1, 0], [101, 555, 556]),     // 5: two member parts unknown
            new(1, 777, [1, 0, 1, 0], [100]),               // 6: the key points to an unknown part
            new(1, 888, [1, 0, 1, 0], [888]),               // 7: the series' own part is unknown (no key)
        ];

        var found = RunInputCheck.Check(series, Hubs, Parts);

        found.Skipped.Order().ShouldBe([1, 2, 3, 4, 5, 6, 7]);
        found.Issues.Select(i => (RunInputCheck.Code(i.Code), i.WarehouseId, i.PartId, i.GroupId)).ShouldBe(
        [
            ("NEGATIVE_QUANTITY", (short?)1, (long?)null, (long?)200),
            ("MISSING_QUANTITY", 2, null, 200),
            ("EMPTY_SERIES", 2, null, 100),
            ("UNKNOWN_HUB", 9, null, 100),
            ("UNKNOWN_PART", 2, 555, 101),
            ("UNKNOWN_PART", 2, 556, 101),
            ("UNKNOWN_KEY_PART", 1, 777, 777),
            ("UNKNOWN_PART", 1, 888, 888),
        ]);
        found.Issues[0].Detail.ShouldContain("Week 2");
        found.Issues.ShouldAllBe(i => i.Detail.EndsWith('.'));
    }

    [Fact]
    public void A_series_is_reported_under_its_first_failing_rule_once()
    {
        var found = RunInputCheck.Check([new(9, 999, [-1, double.NaN, 0], [998])], Hubs, Parts);

        found.Issues.ShouldHaveSingleItem().Code.ShouldBe(RunIssueCode.NegativeQuantity);
        found.Skipped.ShouldBe([0]);
    }

    [Fact]
    public void Every_code_has_its_stored_name()
    {
        Enum.GetValues<RunIssueCode>().Select(RunInputCheck.Code).ShouldBe(
            ["NEGATIVE_QUANTITY", "MISSING_QUANTITY", "EMPTY_SERIES", "UNKNOWN_HUB", "UNKNOWN_PART", "UNKNOWN_KEY_PART", "MODEL_UNAVAILABLE"]);
        Should.Throw<ArgumentOutOfRangeException>(() => RunInputCheck.Code((RunIssueCode)99));
    }
}
