using SmartSpare.Modules.Forecasting.Domain.Forecasting;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The feature groups added after the first backtest (STAGE_8_PLAN 15.15): the agricultural calendar, pooled analogue demand
/// and the category, each a constant when its group is off, and the TSB + model combination.
/// </summary>
public sealed class SeasonFeatureTests
{
    private static readonly AgroCalendar Calendar = new(
    [
        .. Enumerable.Range(1, 26).Select(w => new AgroCalendarWeek(w, "WINTER_REPAIR", 0.7)),
        .. Enumerable.Range(27, 6).Select(w => new AgroCalendarWeek(w, AgroCalendar.HarvestPhase, 1.8)),
        .. Enumerable.Range(33, 21).Select(w => new AgroCalendarWeek(w, "AUTUMN_TILLAGE", 0.9)),
    ]);

    [Fact]
    public void The_calendar_gives_each_season_position_its_phase_weight_and_weeks_to_the_harvest()
    {
        Calendar.PhaseAt(0).ShouldBe("WINTER_REPAIR", "position 0 is ISO week 1");
        Calendar.WeightAt(26).ShouldBe(1.8, "ISO week 27");
        Calendar.WeeksToHarvestAt(0).ShouldBe(26, "from week 1 to week 27");
        Calendar.WeeksToHarvestAt(25).ShouldBe(1);
        Calendar.WeeksToHarvestAt(28).ShouldBe(0, "within the harvest");
        Calendar.WeeksToHarvestAt(32).ShouldBe(46, "after the harvest the next one is a year away: week 33 to week 27 of the next year");
        Calendar.PhaseAt(52).ShouldBe(Calendar.PhaseAt(0), "positions wrap around the 52-week season");
    }

    [Fact]
    public void A_calendar_without_a_harvest_or_a_week_keeps_neutral_values()
    {
        var empty = new AgroCalendar([new AgroCalendarWeek(53, "WINTER_REPAIR", 0.7)]);

        empty.PhaseAt(10).ShouldBe("NONE", "week 53 has no position of its own and every other week is missing");
        empty.WeightAt(10).ShouldBe(1.0);
        empty.WeeksToHarvestAt(10).ShouldBe(52);
    }

    [Fact]
    public void Peer_demand_is_the_mean_of_the_other_series_of_the_same_hub_and_category()
    {
        IReadOnlyList<IReadOnlyList<double>> series =
        [
            new double[] { 1, 0, 4 },
            new double[] { 3, 2, 0 },
            new double[] { 5, 4, 2 },
            new double[] { 9, 9, 9 },
            new double[] { 7, 7, 7 },
        ];
        IReadOnlyList<(string, string)> keys = [("VLN", "FILTERS"), ("VLN", "FILTERS"), ("VLN", "FILTERS"), ("KLP", "FILTERS"), ("VLN", "BELTS")];

        var peers = PeerDemand.Build(series, keys);

        peers[0].ShouldBe([4.0, 3.0, 1.0], "the means of series 2 and 3, never series 1 itself");
        peers[2].ShouldBe([2.0, 1.0, 2.0]);
        peers[3].ShouldBe([0.0, 0.0, 0.0], "alone at its hub: another hub's series is not a peer");
        peers[4].ShouldBe([0.0, 0.0, 0.0], "alone in its category");
        Should.Throw<ArgumentException>(() => PeerDemand.Build(series, keys.Take(2).ToList()));
    }

    [Fact]
    public void The_new_features_describe_the_target_week_and_read_the_peers_before_the_forecast_time_only()
    {
        double[] values = [.. Enumerable.Repeat(1.0, 40)];
        double[] peers = [.. Enumerable.Range(0, 40).Select(t => (double)t)];
        var context = new SeriesContext("VLN", "OIL_FILTER", "JD", DemandClass.Smooth, FirstSeasonPosition: 20, peers, Calendar);

        var row = FeatureBuilder.Row(0, values, context, t: 30, h: 4, seasonalPeriod: 52, label: 0);

        row.SeasonPhase.ShouldBe("WINTER_REPAIR", "the target is period 33: season position (20 + 33) mod 52 = 1, ISO week 2");
        row.SeasonWeight.ShouldBe(0.7f);
        row.WeeksToHarvest.ShouldBe(25f, "from ISO week 2 to week 27");
        FeatureBuilder.Row(0, values, context with { FirstSeasonPosition = 0 }, 30, 1, 52, 0).SeasonPhase
            .ShouldBe("HARVEST", "period 30 from ISO week 1 is ISO week 31");
        row.PeerMean13.ShouldBe((float)Enumerable.Range(17, 13).Average(), "periods 17-29, before the forecast time 30");

        var changedFuture = peers.ToArray();
        changedFuture[30] = 1000;
        FeatureBuilder.Row(0, values, context with { Peers = changedFuture }, 30, 4, 52, 0).ShouldBe(row, "the peers' demand from the forecast time on never leaks");
    }

    [Fact]
    public void A_feature_group_that_is_off_enters_as_a_constant()
    {
        double[] values = [.. Enumerable.Repeat(1.0, 40)];
        var off = new SeriesContext("VLN", "ALL", "JD", DemandClass.Smooth, 0);

        var rows = Enumerable.Range(14, 20).Select(t => FeatureBuilder.Row(0, values, off, t, 1, 52, 0)).ToList();

        rows.Select(r => (r.SeasonPhase, r.SeasonWeight, r.WeeksToHarvest, r.PeerMean13, r.Category)).Distinct()
            .ShouldHaveSingleItem().ShouldBe(("NONE", 0f, 0f, 0f, "ALL"));
    }

    [Fact]
    public void The_combination_is_the_mean_of_two_forecasts_of_the_same_horizon()
    {
        ForecastMethods.Combine([2, 4, 0], [4, 0, 1]).ShouldBe([3.0, 2.0, 0.5]);
        Should.Throw<ArgumentException>(() => ForecastMethods.Combine([1, 2], [1]));
    }
}
