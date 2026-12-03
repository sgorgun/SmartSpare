using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Features.Planning;
using SmartSpare.Modules.Forecasting.Contracts;

namespace SmartSpare.Modules.Fleet;

/// <summary>
/// The maintenance projection and the attach rate (STAGE_8_PLAN 2.3, 14.3, PR 8g1b1) on the worked example of
/// docs/architecture/MAINTENANCE_PLANNING.md, extended to several crossings; the first occurrence equals the due calculation.
/// </summary>
public sealed class MaintenanceProjectionTests
{
    private static readonly DateOnly Today = new(2026, 11, 26);
    private static readonly DateOnly YearOut = new(2027, 9, 1);

    private static ReadingPoint At(DateOnly day, decimal hours) => new(new DateTimeOffset(day.ToDateTime(new TimeOnly(9, 0)), TimeSpan.Zero), hours);

    /// <summary>The combine of the worked example: 500 h and, optionally, 12 months; 300 h on 28 Aug, 440 h on 6 Nov 2026 (2 h/day).</summary>
    private static MaintenanceDueInput Combine(short? months = 12, decimal? lastServed = null, decimal? openOrder = null) =>
        new(500, months, 1.0m, 440, 300, lastServed, openOrder, null, new DateOnly(2025, 6, 15),
            [At(new DateOnly(2026, 8, 28), 300), At(new DateOnly(2026, 11, 6), 440)]);

    [Fact]
    public void The_worked_example_without_the_calendar_falls_due_at_every_500_hours()
    {
        var occurrences = MaintenanceProjection.ProjectOccurrences(Combine(months: null), Today, YearOut);

        occurrences.ShouldBe(
        [
            new MaintenanceOccurrence(new DateOnly(2026, 12, 6), 500, MaintenanceDueTrigger.EngineHours),     // 6 Nov + ⌈60 / 2⌉
            new MaintenanceOccurrence(new DateOnly(2027, 8, 13), 1000, MaintenanceDueTrigger.EngineHours),    // 6 Nov + ⌈560 / 2⌉
        ]);
        MaintenanceProjection.ProjectOccurrences(Combine(months: null), Today, Today.AddDays(7 * 12)).Count.ShouldBe(1, "a 12-week horizon holds one");
    }

    [Fact]
    public void An_overdue_calendar_service_visits_now_and_serves_the_threshold_it_is_within_50_hours_of()
    {
        // 15 Jun 2026 is overdue; the visit is today, at about 480 h, so it serves the 500 h threshold too: no second visit on 6 Dec.
        var occurrences = MaintenanceProjection.ProjectOccurrences(Combine(), Today, YearOut);

        occurrences.ShouldBe(
        [
            new MaintenanceOccurrence(new DateOnly(2026, 6, 15), 500, MaintenanceDueTrigger.Calendar),
            new MaintenanceOccurrence(new DateOnly(2027, 8, 13), 1000, MaintenanceDueTrigger.EngineHours),
        ]);
    }

    [Theory]
    [InlineData((short)12)]
    [InlineData(null)]
    public void The_first_occurrence_is_the_due_date_of_the_calculation(short? months)
    {
        var input = Combine(months);

        MaintenanceProjection.ProjectOccurrences(input, Today, YearOut)[0].DueOn
            .ShouldBe(MaintenanceDueCalculator.Calculate(input, Today).DueDate!.Value, "the projection extends fn_maintenance_due, it does not change it");
        MaintenanceProjection.ProjectOccurrences(input, Today, YearOut)[0].Threshold
            .ShouldBe(MaintenanceDueCalculator.Calculate(input, Today).DueEngineHours);
    }

    [Fact]
    public void An_open_order_serves_the_next_threshold_and_calendar_date_so_they_are_not_projected_again()
    {
        var occurrences = MaintenanceProjection.ProjectOccurrences(Combine(lastServed: 500, openOrder: 500), Today, YearOut);

        occurrences.ShouldAllBe(o => o.DueOn > Today, "the order's own service travels as open-order demand");
        occurrences[0].ShouldBe(new MaintenanceOccurrence(new DateOnly(2027, 6, 15), 1000, MaintenanceDueTrigger.Calendar));
        occurrences.Select(o => o.Threshold).ShouldBe([1000m, 1000m], "the June visit at about 880 h leaves the 1,000 h service for August");
    }

    [Fact]
    public void Without_a_usage_rate_or_a_calendar_interval_nothing_can_be_projected()
    {
        var input = new MaintenanceDueInput(500, null, 1.0m, 440, 440, null, null, null, null, [At(Today, 440)]);

        MaintenanceProjection.ProjectOccurrences(input, Today, YearOut).ShouldBeEmpty();
    }

    [Fact]
    public void Due_events_count_the_thresholds_crossed_or_the_calendar_intervals_ended_whichever_are_more()
    {
        var input = new MaintenanceDueInput(500, 12, 1.0m, 1120, 300, null, null, null, new DateOnly(2025, 6, 15),
            [At(new DateOnly(2026, 8, 28), 300), At(new DateOnly(2026, 11, 6), 440), At(new DateOnly(2026, 11, 20), 1120)]);

        MaintenanceProjection.DueEventsBetween(input, new DateOnly(2026, 9, 1), Today).ShouldBe(2, "300 h → 1,120 h crosses 500 and 1,000");
        MaintenanceProjection.DueEventsBetween(input, new DateOnly(2026, 1, 1), new DateOnly(2026, 8, 1))
            .ShouldBe(1, "no reading by 1 Jan, but the 12-month interval ended on 15 Jun 2026");
        MaintenanceProjection.DueEventsBetween(input, Today, Today).ShouldBe(0);
    }

    [Fact]
    public void The_attach_rate_is_completed_over_due_per_group_with_the_overall_rate_for_thin_groups_and_a_cap_at_one()
    {
        var (byGroup, overall) = AttachRate.Calculate(new Dictionary<string, (int, int)>
        {
            ["combines"] = (30, 15),
            ["balers"] = (5, 5),
            ["tractors"] = (25, 30),
        });

        overall.ShouldBe(0.8333m, "50 completed of 60 due");
        byGroup["combines"].ShouldBe(0.5m);
        byGroup["balers"].ShouldBe(overall, "5 due events are too few for a rate of their own");
        byGroup["tractors"].ShouldBe(1m, "more orders than due services (an early service) cap at 1");
        AttachRate.Calculate(new Dictionary<string, (int, int)> { ["combines"] = (19, 2) }).ByGroup["combines"]
            .ShouldBe(1m, "a fleet with fewer than 20 due events stays uncalibrated");
    }

    [Fact]
    public void A_hub_gets_its_calibrated_projection_and_its_open_orders_and_an_empty_hub_still_answers()
    {
        var asOf = new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
        // 50 h service, 0 h before the 52-week window → 2,000 h now: 40 due events in it, 20 planned orders completed → rate 0.5.
        var busy = new MaintenanceDueInput(50, null, 1.0m, 2000, 0, null, null, null, null,
            [At(Today.AddDays(-400), 0), At(Today.AddDays(-60), 1600), At(Today.AddDays(-1), 2000)]);
        var data = new MaintenanceSnapshotData(
            [5, 3],
            [new PlannedMachine(77, 3, 12, 1, 2, 901, busy)],
            new Dictionary<int, IReadOnlyList<KitPart>> { [901] = [new KitPart(1042, 2)] },
            [new OpenOrderKitLine(3, 78, 14, 2001, 3), new OpenOrderKitLine(3, 79, 14, 2002, 0)],
            new Dictionary<(short, short), int> { [(1, 2)] = 20 });

        var answers = MaintenanceSnapshotAnswer.Events(new PlanningSnapshotRequested(41, asOf, 12, false), data, asOf);

        answers.Select(a => a.WarehouseId).ShouldBe([(short)3, (short)5]);
        answers[1].Lines.ShouldBeEmpty("a hub without machines due still answers, so the snapshot can complete");
        var projected = answers[0].Lines.Where(l => l.Source == MaintenanceDemandSources.Projected).ToList();
        projected.ShouldNotBeEmpty();
        projected.ShouldAllBe(l => l.PartId == 1042 && l.AttachRate == 0.5m && l.Quantity == l.UncalibratedQuantity / 2 && l.MachineCount == 1);
        projected.ShouldAllBe(l => l.WeekStart.DayOfWeek == DayOfWeek.Monday && l.WeekStart >= MaintenanceSnapshotAnswer.WeekOf(Today));
        projected.ShouldAllBe(l => l.MachineModelIds.Count == 1 && l.MachineModelIds[0] == 12);
        var open = answers[0].Lines.Single(l => l.Source == MaintenanceDemandSources.OpenOrder);
        open.MachineModelIds.ShouldBe([14]);
        var models = open.MachineModelIds;
        open.ShouldBe(
            new MaintenanceDemandLine(2001, new DateOnly(2026, 11, 23), 3, 3, 1, MaintenanceDemandSources.OpenOrder, 1, models),
            "an open order's unheld kit counts in the snapshot's week at rate 1; a fully held one not at all");
        MaintenanceSnapshotAnswer.WeekOf(new DateOnly(2026, 11, 29)).ShouldBe(new DateOnly(2026, 11, 23), "Sunday belongs to the week of Monday 23 Nov");
    }

    [Fact]
    public void MaintenanceDemandCaptured_round_trips_through_the_outbox_with_model_ids_and_no_customer()
    {
        var at = new DateTimeOffset(2026, 11, 26, 8, 0, 0, TimeSpan.Zero);
        var sent = new MaintenanceDemandCaptured(41, 3, at, at,
            [new MaintenanceDemandLine(1042, new DateOnly(2026, 12, 7), 1.5m, 3, 0.5m, MaintenanceDemandSources.Projected, 2, [12, 14])])
        { OccurredAt = at };
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);

        var received = IntegrationEventSerializer.Deserialize(message.Type, message.Payload).ShouldBeOfType<MaintenanceDemandCaptured>();

        (received with { Lines = sent.Lines }).ShouldBe(sent);
        received.Lines[0].MachineModelIds.ShouldBe([12, 14]);
        (received.Lines[0] with { MachineModelIds = sent.Lines[0].MachineModelIds }).ShouldBe(sent.Lines[0]);
        message.Payload.ShouldNotContain("customer", Case.Insensitive);
    }
}
