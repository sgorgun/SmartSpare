using System.Reflection;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Domain.ServiceOrders;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Fleet;

/// <summary>
/// The double-counting rule on Fleet's side (ADR 0034 amendment, STAGE_8_PLAN 14.2): the part of a service order line that
/// the maintenance plan's kit prescribes is sent as <see cref="ServiceOrderKitLine.PlannedQuantity"/>, so the forecast
/// leaves planned kits out of its statistical series and keeps repairs and parts added beyond the kit.
/// </summary>
public sealed class PlannedKitShareTests
{
    private static readonly Guid Engineer = Guid.Parse("00000000-0000-4000-8000-000000000004");

    private static void SetId(Entity<long> entity, long id) =>
        typeof(Entity<long>).GetProperty(nameof(Entity<long>.Id), BindingFlags.Public | BindingFlags.Instance)!.SetValue(entity, id);

    [Theory]
    [InlineData(true, 2, 0, 2, 2)]      // the kit's own quantity: all planned
    [InlineData(true, 3, 0, 2, 2)]      // one more than the kit: that one is repair demand
    [InlineData(true, 1, 0, 2, 1)]      // less than the kit: what is used is planned
    [InlineData(true, 2, 0, 0, 0)]      // a part the kit does not hold (added during the service)
    [InlineData(false, 2, 0, 2, 0)]     // a repair order prescribes nothing
    [InlineData(true, 3, 1, 2, 1)]      // one issued already counts as planned first: 1 planned of the 2 open
    [InlineData(true, 3, 2, 2, 0)]      // the planned two are issued: the open one is repair demand
    [InlineData(true, 2, 2, 2, 0)]      // nothing open
    public void The_planned_part_of_a_line_is_at_most_the_kit_and_issued_parts_count_first(
        bool isPlanned, int required, int issued, int kit, int expected) =>
        PlannedKitShare.OfOpenQuantity(isPlanned, required, issued, kit).ShouldBe(expected);

    [Fact]
    public void A_planned_order_with_an_added_part_sends_the_kit_as_planned_and_the_added_part_as_repair()
    {
        var order = ServiceOrder.DraftFromPlan(501, 21, 5, 500, 512, Engineer, [new(1002, 2)]).Value;
        order.AddLine(new(3001, 1)).IsSuccess.ShouldBeTrue();
        SetId(order.Lines[0], 71);
        SetId(order.Lines[1], 72);
        var kit = new Dictionary<long, decimal> { [1002] = 2 };

        var planned = PlannedKitShare.OfOpenQuantities(order, kit);

        planned[order.Lines.Single(l => l.PartId == 1002).Id].ShouldBe(2);
        planned[order.Lines.Single(l => l.PartId == 3001).Id].ShouldBe(0, "a belt added during the service is stochastic demand");
    }

    [Fact]
    public void A_repair_order_sends_every_line_as_repair_demand_whatever_a_kit_says()
    {
        var order = ServiceOrder.DraftRepair(501, 5, 512, Engineer, [new(1002, 1)]).Value;
        SetId(order.Lines[0], 71);

        PlannedKitShare.OfOpenQuantities(order, new Dictionary<long, decimal> { [1002] = 1 }).Values.ShouldAllBe(q => q == 0);
    }

    [Fact]
    public void A_message_written_before_the_field_existed_reads_as_an_unknown_planned_quantity()
    {
        var sent = new ServiceOrderCompleted(9001, "SO-2026-000412", 5, [new ServiceOrderKitLine(71, 1002, 30, 20)], Engineer, DateTimeOffset.UnixEpoch);
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);
        var older = message.Payload.Replace(",\"plannedQuantity\":20", string.Empty, StringComparison.Ordinal);
        older.ShouldNotContain("plannedQuantity");

        var received = IntegrationEventSerializer.Deserialize(message.Type, older).ShouldBeOfType<ServiceOrderCompleted>();

        received.Lines.ShouldBe([new ServiceOrderKitLine(71, 1002, 30)]);
        received.Lines[0].PlannedQuantity.ShouldBeNull("unknown, not 0: Inventory records nothing and fleet.planned-kit-publish states the share");
    }

    [Fact]
    public void The_backfill_event_carries_every_share_and_the_job_s_system_user()
    {
        var sent = new PlannedKitSharesStated([new PlannedKitShareLine(71, 20), new PlannedKitShareLine(72, 1)], Engineer);

        var message = IntegrationEventSerializer.ToOutboxMessage(sent);
        var received = IntegrationEventSerializer.Deserialize(message.Type, message.Payload).ShouldBeOfType<PlannedKitSharesStated>();

        received.Lines.ShouldBe([new PlannedKitShareLine(71, 20), new PlannedKitShareLine(72, 1)]);
        received.ActorId.ShouldBe(Engineer);
    }
}
