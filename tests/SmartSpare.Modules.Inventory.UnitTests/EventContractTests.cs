using System.Text.Json;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Inventory.Contracts;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Inventory.Features.Demand;
using SmartSpare.Modules.Inventory.Features.Planning;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// The integration event contracts of Inventory (MODULE_MAPPING 3.5). They are defined before their first consumer and
/// written to the outbox only from the stage that adds it (STAGE_5_PLAN section 4.1), so these tests pin the wire format
/// the consumers of stages 6 and 8 will read: the outbox type name and the JSON of the payload, round trip included.
/// </summary>
public sealed class EventContractTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 26, 9, 30, 0, TimeSpan.Zero);
    private static readonly Guid Planner = Guid.Parse("6f1c2a9e-3b7d-4c11-9a52-0d8e4b7f3a21");

    public static TheoryData<string> EventTypes =>
        [nameof(TransferApproved), nameof(TransferCancelled), nameof(TransferRejected), nameof(PartCatalogChanged), nameof(ServiceKitReserved), nameof(ServiceKitReservationExpired), nameof(DemandWeekChanged), nameof(PartDemandKeysChanged), nameof(StockPositionsCaptured)];

    [Fact]
    public void TransferApproved_round_trips_through_the_outbox_with_a_stable_shape()
    {
        var sent = new TransferApproved(412, "TR-2026-000412", 3, 5, IsUrgent: false, RecommendationId: 77,
            [new TransferredPart(1042, 11), new TransferredPart(1043, 2.5m)], Planner, At)
        { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var approved = received.ShouldBeOfType<TransferApproved>();
        (approved with { Lines = sent.Lines }).ShouldBe(sent, "every scalar member survives the round trip");
        approved.Lines.ShouldBe(sent.Lines);
        PropertyNames(json).ShouldBe(
            ["id", "occurredAt", "transferOrderId", "number", "fromWarehouseId", "toWarehouseId", "isUrgent", "recommendationId",
             "lines", "approvedBy", "approvedAt"], ignoreOrder: true);
        json.GetProperty("lines")[1].GetProperty("quantity").GetDecimal().ShouldBe(2.5m);
    }

    [Fact]
    public void TransferCancelled_round_trips_and_keeps_a_null_recommendation()
    {
        var sent = new TransferCancelled(412, "TR-2026-000412", RecommendationId: null, "Customer cancelled", At);

        var (received, json) = RoundTrip(sent);

        received.ShouldBeOfType<TransferCancelled>().ShouldBeEquivalentTo(sent);
        json.GetProperty("recommendationId").ValueKind.ShouldBe(JsonValueKind.Null);
        json.GetProperty("reason").GetString().ShouldBe("Customer cancelled");
    }

    [Fact]
    public void TransferRejected_carries_the_database_error_code()
    {
        var sent = new TransferRejected(77, "SS201", "Donor warehouse 3 would fall below its safety stock");

        var (received, json) = RoundTrip(sent);

        received.ShouldBeOfType<TransferRejected>().ShouldBeEquivalentTo(sent);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "recommendationId", "errorCode", "message"], ignoreOrder: true);
    }

    [Fact]
    public void PartCatalogChanged_carries_part_snapshots_within_its_chunk_size()
    {
        var sent = new PartCatalogChanged([new PartSnapshot(1042, "JD", "RE900001", "Engine oil filter", "PCS", IsActive: true)]);

        var (received, json) = RoundTrip(sent);

        received.ShouldBeOfType<PartCatalogChanged>().Parts.ShouldHaveSingleItem().ShouldBe(sent.Parts[0]);
        PropertyNames(json.GetProperty("parts")[0]).ShouldBe(
            ["partId", "brandCode", "oemPartNumber", "description", "unitOfMeasure", "isActive", "brandId", "categoryCode"], ignoreOrder: true);
        PartCatalogChanged.MaxParts.ShouldBe(500, "40 messages for a 20,000-part import (ADR 0017 §5)");
    }

    [Fact]
    public void ServiceKitReserved_round_trips_with_its_lines_and_actor()
    {
        var sent = new ServiceKitReserved(9001, [new ReservedKitLine(71, 1), new ReservedKitLine(72, 12.5m)], FullyReserved: false, At.AddDays(7), Planner)
        { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var reserved = received.ShouldBeOfType<ServiceKitReserved>();
        (reserved with { Lines = sent.Lines }).ShouldBe(sent);
        reserved.Lines.ShouldBe(sent.Lines);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "serviceOrderId", "lines", "fullyReserved", "expiresAt", "actorId"], ignoreOrder: true);
        json.GetProperty("lines")[1].GetProperty("reservedQty").GetDecimal().ShouldBe(12.5m);
        reserved.ShouldBeAssignableTo<SmartSpare.SharedKernel.IActedByUser>()!.ActorId.ShouldBe(Planner);
    }

    [Fact]
    public void ServiceKitReservationExpired_names_the_lines_and_the_time()
    {
        var sent = new ServiceKitReservationExpired([71, 72], At) { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var expired = received.ShouldBeOfType<ServiceKitReservationExpired>();
        expired.LineIds.ShouldBe([71L, 72L]);
        expired.ExpiredAt.ShouldBe(At);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "lineIds", "expiredAt"], ignoreOrder: true);
        ServiceKitReservationExpired.MaxLines.ShouldBe(500);
    }

    [Fact]
    public void DemandWeekChanged_round_trips_with_the_week_as_a_date_and_the_three_quantities()
    {
        var sent = new DemandWeekChanged(3, new DateOnly(2026, 11, 30), 7,
            [new DemandWeekLine(1042, 4, 1, 2), new DemandWeekLine(1043, 0, 1, 0)])
        { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var week = received.ShouldBeOfType<DemandWeekChanged>();
        (week with { Lines = sent.Lines }).ShouldBe(sent);
        week.Lines.ShouldBe(sent.Lines);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "warehouseId", "weekStart", "revision", "lines"], ignoreOrder: true);
        json.GetProperty("weekStart").GetString().ShouldBe("2026-11-30");
        PropertyNames(json.GetProperty("lines")[0]).ShouldBe(["partId", "saleQty", "repairQty", "plannedKitQty"], ignoreOrder: true);
    }

    [Fact]
    public void A_claimed_week_becomes_one_event_in_part_order_and_an_empty_week_clears_the_copy()
    {
        var week = new ClaimedDemandWeek(3, new DateOnly(2026, 11, 30), 7);

        var changed = DemandWeekEvents.Event(week, [new DemandWeekRow(1043, 0, 1, 0), new DemandWeekRow(1042, 4, 1, 2)]);

        (changed.WarehouseId, changed.WeekStart, changed.Revision).ShouldBe(((short)3, new DateOnly(2026, 11, 30), 7L));
        changed.Lines.ShouldBe([new DemandWeekLine(1042, 4, 1, 2), new DemandWeekLine(1043, 0, 1, 0)]);
        DemandWeekEvents.Event(week, []).Lines.ShouldBeEmpty("a week whose demand was all flagged exceptional is cleared in the copy");
    }

    [Fact]
    public void PartDemandKeysChanged_round_trips_with_its_revision_and_the_whole_set()
    {
        var sent = new PartDemandKeysChanged(12, [new PartDemandKey(1042, 1044, 1044, 2), new PartDemandKey(1043, 1043, 1042, 1)]) { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var keys = received.ShouldBeOfType<PartDemandKeysChanged>();
        keys.Revision.ShouldBe(12);
        keys.Keys.ShouldBe(sent.Keys);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "revision", "keys"], ignoreOrder: true);
        PropertyNames(json.GetProperty("keys")[0]).ShouldBe(["partId", "currentPartId", "groupId", "factor"], ignoreOrder: true);
    }

    [Fact]
    public void The_claimed_demand_keys_become_one_event_in_part_order_and_no_links_clear_the_copy()
    {
        var changed = DemandWeekEvents.Keys(5, [new PartDemandKeyRow(1043, 1043, 1042, 1), new PartDemandKeyRow(1042, 1044, 1044, 0.5m)]);

        changed.Revision.ShouldBe(5);
        changed.Keys.ShouldBe([new PartDemandKey(1042, 1044, 1044, 0.5m), new PartDemandKey(1043, 1043, 1042, 1)]);
        DemandWeekEvents.Keys(6, []).Keys.ShouldBeEmpty("removing the last link publishes an empty set, which clears the copy");
    }

    [Fact]
    public void A_part_snapshot_carries_its_brand_id_and_an_older_message_reads_without_it()
    {
        var sent = new PartCatalogChanged([new PartSnapshot(1042, "JD", "RE504836", "Oil filter", "PCS", true, 3)]) { OccurredAt = At };
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);
        var older = message.Payload.Replace(",\"brandId\":3", string.Empty, StringComparison.Ordinal);
        older.ShouldNotContain("brandId");

        IntegrationEventSerializer.Deserialize(message.Type, message.Payload).ShouldBeOfType<PartCatalogChanged>().Parts[0].BrandId.ShouldBe((short)3);
        IntegrationEventSerializer.Deserialize(message.Type, older).ShouldBeOfType<PartCatalogChanged>().Parts[0].BrandId.ShouldBeNull();
    }

    [Fact]
    public void A_part_snapshot_carries_its_category_and_an_older_message_reads_without_it()
    {
        var sent = new PartCatalogChanged([new PartSnapshot(1042, "JD", "RE504836", "Oil filter", "PCS", true, 3, "OIL_FILTER")]) { OccurredAt = At };
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);
        var older = message.Payload.Replace(",\"categoryCode\":\"OIL_FILTER\"", string.Empty, StringComparison.Ordinal);
        older.ShouldNotContain("categoryCode");

        IntegrationEventSerializer.Deserialize(message.Type, message.Payload).ShouldBeOfType<PartCatalogChanged>().Parts[0].CategoryCode.ShouldBe("OIL_FILTER");
        IntegrationEventSerializer.Deserialize(message.Type, older).ShouldBeOfType<PartCatalogChanged>().Parts[0].CategoryCode.ShouldBeNull();
    }

    [Fact]
    public void StockPositionsCaptured_round_trips_with_the_levels_and_the_planners_mark()
    {
        var sent = new StockPositionsCaptured(41, 3, At,
            [new StockPositionLine(1042, 11, 4, 6, 30, true, "Rasa K.", At), new StockPositionLine(1043, 0, 0, 2, null, false, null, null)])
        { OccurredAt = At };

        var (received, json) = RoundTrip(sent);

        var captured = received.ShouldBeOfType<StockPositionsCaptured>();
        (captured with { Lines = sent.Lines }).ShouldBe(sent);
        captured.Lines.ShouldBe(sent.Lines);
        PropertyNames(json).ShouldBe(["id", "occurredAt", "snapshotId", "warehouseId", "capturedAt", "lines"], ignoreOrder: true);
        PropertyNames(json.GetProperty("lines")[0]).ShouldBe(
            ["partId", "available", "inTransit", "safetyStock", "maxStock", "levelsSetByPlanner", "levelsSetBy", "levelsSetAt"], ignoreOrder: true);
    }

    [Fact]
    public void A_snapshot_is_answered_once_per_active_hub_with_the_planner_named_and_a_backtest_is_not_answered()
    {
        var request = new PlanningSnapshotRequested(41, At, 12, IsBacktest: false);
        var rows = new[]
        {
            new StockSnapshotRow(3, 1043, 0, 0, 2, null, null, null, null),
            new StockSnapshotRow(3, 1042, 11, 4, 6, 30, Planner, At, "Rasa Kazlauskienė"),
            new StockSnapshotRow(5, 1042, 2, 0, 1, null, Planner, At, null),
        };

        var answers = StockSnapshotAnswer.Events(request, [5, 3, 7], rows, At);

        answers.Select(a => a.WarehouseId).ShouldBe([(short)3, (short)5, (short)7], "every active hub answers, in hub order");
        answers.ShouldAllBe(a => a.SnapshotId == 41 && a.CapturedAt == At);
        answers[0].Lines.Select(l => l.PartId).ShouldBe([1042L, 1043L]);
        answers[0].Lines[0].ShouldBe(new StockPositionLine(1042, 11, 4, 6, 30, true, "Rasa K.", At));
        answers[0].Lines[1].ShouldBe(new StockPositionLine(1043, 0, 0, 2, null, false, null, null), "computed levels carry no planner");
        answers[1].Lines.ShouldHaveSingleItem().LevelsSetBy.ShouldBe(StockSnapshotAnswer.UnknownEmployee);
        answers[2].Lines.ShouldBeEmpty("a hub without stocked parts still answers, so the snapshot can complete");
        StockSnapshotAnswer.Events(request with { IsBacktest = true }, [3], rows, At).ShouldBeEmpty("a backtest asks Fleet only");
    }

    [Theory]
    [MemberData(nameof(EventTypes))]
    public void Outbox_type_names_are_namespace_type_and_assembly_without_a_version(string name)
    {
        var type = typeof(TransferApproved).Assembly.GetType($"SmartSpare.Modules.Inventory.Contracts.{name}")!;

        IntegrationEventSerializer.TypeName(type).ShouldBe($"SmartSpare.Modules.Inventory.Contracts.{name}, SmartSpare.Modules.Inventory.Contracts");
        IntegrationEventSerializer.ResolveType(IntegrationEventSerializer.TypeName(type)).ShouldBe(type);
    }

    private static (object Received, JsonElement Json) RoundTrip(SmartSpare.SharedKernel.IIntegrationEvent sent)
    {
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);
        message.Id.ShouldBe(sent.Id);
        var received = IntegrationEventSerializer.Deserialize(message.Type, message.Payload);
        return (received, JsonDocument.Parse(message.Payload).RootElement.Clone());
    }

    private static List<string> PropertyNames(JsonElement json) => [.. json.EnumerateObject().Select(p => p.Name)];
}
