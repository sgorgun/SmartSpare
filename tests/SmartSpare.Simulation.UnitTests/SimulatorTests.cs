using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Simulation;

/// <summary>
/// The course of the simulated days and the rules (SIMULATION_PROTOCOL.md, sections 3 and 7) on hand-made data, and on a small
/// dataset the property the whole comparison rests on: no decision knows anything of the future.
/// </summary>
public sealed class SimulatorTests
{
    private const int Start = 7 * Timeline.StartWeek;

    /// <summary>The first scored day.</summary>
    private const int Measured = 7 * Timeline.FirstMeasuredWeek;

    /// <summary>A model small enough for a unit test; the simulation itself uses the served hyperparameters.</summary>
    private static readonly FastTreeSettings Small = FastTreeSettings.Default with { Trees = 5, MinExamplesPerLeaf = 5 };

    private static readonly SimulatedPart Blade = new(1, "CLAAS", "KNIVES", Unit.Pieces, 10m, 14, 1, 1);

    [Theory]
    [InlineData(10, 28, 60, 100)]       // 10 x (4 + 2) = 60; + 4 weeks = 100
    [InlineData(0.3, 21, 2, 3)]         // 1.5 and 2.7 are rounded up to whole units
    [InlineData(0, 21, 0, 0)]
    public void Legacy_levels_are_the_average_over_the_lead_time_plus_two_weeks_and_four_weeks_more(double average, int leadDays, int minimum, int maximum) =>
        LegacyRules.Levels(average, leadDays, new LegacySettings()).ShouldBe((minimum, maximum));

    [Fact]
    public void Legacy_levels_are_recalculated_on_the_dates_of_the_protocol()
    {
        static IEnumerable<DateOnly> Dates(Recalculation r) => LegacyRules.RecalculationWeeks(r).Select(Timeline.Monday);

        Dates(Recalculation.April).ShouldBe([new(2022, 4, 4), new(2023, 4, 3), new(2024, 4, 1), new(2025, 4, 7)]);
        Dates(Recalculation.January).ShouldBe([new(2022, 1, 3), new(2023, 1, 2), new(2024, 1, 1), new(2025, 1, 6)]);
        Dates(Recalculation.Every13Weeks).Take(2).ShouldBe([new(2023, 10, 2), new(2024, 1, 1)]);
        Dates(Recalculation.Every13Weeks).Count().ShouldBe(9);
    }

    [Fact]
    public void Legacy_levels_at_the_start_come_from_the_13_weeks_before_the_last_recalculation()
    {
        // 13 pieces in the 13 weeks before 3 April 2023 (one a week), 130 in the 13 weeks before the start: April remembers one a week.
        var april = Timeline.WeekOf(new DateOnly(2023, 4, 3));
        var data = Data([.. Enumerable.Range(april - 13, 13).Select(w => (7 * w, 1)), .. Enumerable.Range(Timeline.StartWeek - 13, 13).Select(w => (7 * w, 10))], stock: 0);

        FirstOrder(data, Recalculation.April).ShouldBe(8, "1 x (2 + 2 + 4)");
        FirstOrder(data, Recalculation.Every13Weeks).ShouldBe(80, "10 x (2 + 2 + 4)");

        static int FirstOrder(Dataset data, Recalculation recalculation)
        {
            var orders = new List<Order>();
            Simulate(data, new LegacyRules(data, new LegacySettings(Recalculation: recalculation)), untilWeek: Timeline.StartWeek + 1, onDecision: (_, o) => orders.AddRange(o));
            return orders.ShouldHaveSingleItem().Quantity;
        }
    }

    [Fact]
    public void Demand_is_served_from_the_hub_s_own_stock_and_the_rest_is_lost()
    {
        var data = Data([(Measured, 3), (Measured + 1, 4)], stock: 5);
        var measures = Simulate(data, new NoOrders()).Measures.ToResult();

        var cell = measures.Fill.ShouldHaveSingleItem();
        (cell.Unit, cell.Year, cell.Peak, cell.Requested, cell.Served).ShouldBe((Unit.Pieces, 2024, false, 7L, 5L), "3 of 3, then 2 of 4");
    }

    [Fact]
    public void An_order_arrives_after_its_lead_time_before_that_day_s_demand_and_a_transfer_the_next_day()
    {
        // Lead time 14 days: ordered on the first measured Monday, there on the Monday two weeks later, one day too late for the Sunday.
        var data = Data([(Measured + 13, 1), (Measured + 14, 1)], stock: 0);
        Simulate(data, new Scripted((Timeline.FirstMeasuredWeek, new Order(0, 5)))).Measures.ToResult().Fill.Single().Served.ShouldBe(1);

        var two = Data([(Measured, 1), (Measured + 1, 1)], stock: 0, donorStock: 9);
        var outcome = Simulate(two, new Scripted((Timeline.FirstMeasuredWeek, new Order(0, 9, From: 1, CostEur: 45))));
        outcome.Measures.ToResult().Fill.Single().Served.ShouldBe(1, "not on Monday, but on Tuesday");
        var orders = outcome.Measures.ToResult().Orders.Single();
        (orders.Transfers, orders.PiecesTransferred, orders.TransportCostEur, orders.Purchases).ShouldBe((1, 9L, 45m, 0));
    }

    [Fact]
    public void Backorders_wait_and_are_served_first_but_never_count_as_served_on_time()
    {
        var data = Data([(Measured, 4), (Measured + 14, 3)], stock: 1);
        var variant = Variant.Find(Variant.AsIs) with { Backorders = true };
        var seen = new List<int>();
        var rules = new Scripted((Timeline.FirstMeasuredWeek, new Order(0, 5))) { OnStock = s => seen.Add(s.Waiting[0]) };

        var cell = Simulate(data, rules, variant).Measures.ToResult().Fill.ShouldHaveSingleItem();

        // 1 at once and 3 wait; the 5 that arrive serve the 3 first and leave 2 for the 3 requested that day.
        (cell.Requested, cell.Served).ShouldBe((7L, 3L));
        seen[Timeline.FirstMeasuredWeek - Timeline.StartWeek + 1].ShouldBe(3);
        seen[^1].ShouldBe(1);
    }

    [Fact]
    public void The_history_holds_served_units_or_all_requested_ones_in_the_run_that_says_so()
    {
        var data = Data([(Measured, 4)], stock: 1);
        double Seen(Variant variant)
        {
            var last = 0.0;
            Simulate(data, new Scripted { OnStock = s => last = s.Week > Timeline.FirstMeasuredWeek ? s.History(0, Timeline.FirstMeasuredWeek, 1)[0] : 0 }, variant);
            return last;
        }

        Seen(Variant.Find(Variant.AsIs)).ShouldBe(1);
        Seen(Variant.Find(Variant.AsIs) with { FullDemandSeen = true }).ShouldBe(4);
    }

    [Fact]
    public void Stock_is_non_moving_when_nothing_was_served_for_12_months()
    {
        // The last sale is on 1 January 2024: the stock counts as moving until 1 January 2025, so on every Sunday of 2024.
        var data = Data([(Measured, 1)], stock: 11, donorStock: 10);
        var stock = Simulate(data, new NoOrders()).Measures.ToResult().Stock;

        stock.Select(y => y.AverageValueEur).ShouldBe([200.0, 200.0], "10 and 10 pieces at 10 euro");
        stock[0].NonMovingShare.ShouldBe(0.5, 1e-9, "the second hub never sells");
        stock[1].NonMovingShare.ShouldBe(1.0, 1e-9);
        stock[1].NonMovingShareOfNew.ShouldBe(0, 1e-9, "both positions were non-moving at the start already");
    }

    [Fact]
    public void Rules_cannot_read_a_week_that_is_not_over()
    {
        var stock = new StockView(1) { Week = 110 };

        stock.History(0, 109, 1).Length.ShouldBe(1);
        Should.Throw<InvalidOperationException>(() => stock.History(0, 109, 2).Length);
    }

    [Theory]
    [InlineData(Variant.AsIs)]
    [InlineData(Variant.WithTransfers)]
    [InlineData(Variant.BenchmarkForecast)]
    [InlineData(Variant.WithTransfers + "-ungated")]
    public void No_decision_changes_when_all_demand_after_it_changes(string id)
    {
        var variant = Variant.Find(id);
        var changeWeek = Timeline.StartWeek + 15;   // after the second training
        var data = DatasetGenerator.Generate(9005, variant.Data, 24);
        var changed = data with
        {
            Demand = [.. data.Demand.Where(d => d.Day < 7 * changeWeek), .. data.Demand.Where(d => d.Day >= 7 * changeWeek && d.Position % 2 == 0).Select(d => d with { Quantity = (3 * d.Quantity) + 40 })],
        };

        var (before, after) = (Decisions(data, variant, changeWeek + 6), Decisions(changed, variant, changeWeek + 6));

        before.Take(16).ShouldBe(after.Take(16), "every decision up to and including the Monday of the change");
        before.Take(16).ShouldContain(d => d.Length > 0, "the rules did order something");
        before.ShouldNotBe(after, "the change does reach the later decisions, so the test can fail");
    }

    [Fact]
    public void Without_transfers_every_shortage_is_bought_and_with_them_part_of_it_moves()
    {
        var without = Variant.Find(Variant.WithoutTransfers);
        var data = DatasetGenerator.Generate(9006, without.Data, 40);
        SimulationOutcome Run(Variant v) => new Simulator(data, v, new SmartSpareRules(data, v, Small)).Run(Timeline.StartWeek + 6);
        var (b, c) = (Run(without), Run(Variant.Find(Variant.WithTransfers)));

        (b.Checks.Transfers, b.Rules.Trainings).ShouldBe((0, 1));
        b.Checks.Purchases.ShouldBeGreaterThan(0);
        c.Checks.Transfers.ShouldBeGreaterThan(0);
        c.Checks.Requested.ShouldBe(b.Checks.Requested, "the same demand");
    }

    /// <summary>Every Monday's orders as text, so that two runs compare by value.</summary>
    private static List<string> Decisions(Dataset data, Variant variant, int untilWeek)
    {
        var decisions = new List<string>();
        IReplenishmentRules rules = variant.Legacy is { } legacy ? new LegacyRules(data, legacy) : new SmartSpareRules(data, variant, Small);
        new Simulator(data, variant, rules) { OnDecision = (_, orders) => decisions.Add(string.Join(';', orders)) }.Run(untilWeek);
        return decisions;
    }

    private static SimulationOutcome Simulate(
        Dataset data, IReplenishmentRules rules, Variant? variant = null, int untilWeek = Timeline.Weeks, Action<int, IReadOnlyList<Order>>? onDecision = null) =>
        new Simulator(data, variant ?? Variant.Find(Variant.AsIs), rules) { OnDecision = onDecision }.Run(untilWeek);

    /// <summary>One part at the first hub with the given demand and stock, and at a second hub that only holds stock.</summary>
    private static Dataset Data(IEnumerable<(int Day, int Quantity)> demand, int stock, int donorStock = 0) =>
        new(9000, new DatasetOptions(), [Blade], [new Position(0, 0, false, stock), new Position(1, 0, false, donorStock)],
            [.. demand.OrderBy(d => d.Day).Select(d => new DemandLine(d.Day, 0, d.Quantity))], 1);

    private sealed class NoOrders : IReplenishmentRules
    {
        public RuleRecord Record { get; } = new();

        public IReadOnlyList<Order> Decide(StockView stock) => [];
    }

    private sealed class Scripted(params (int Week, Order Order)[] orders) : IReplenishmentRules
    {
        public Action<StockView>? OnStock { get; init; }

        public RuleRecord Record { get; } = new();

        public IReadOnlyList<Order> Decide(StockView stock)
        {
            OnStock?.Invoke(stock);
            return [.. orders.Where(o => o.Week == stock.Week).Select(o => o.Order)];
        }
    }
}
