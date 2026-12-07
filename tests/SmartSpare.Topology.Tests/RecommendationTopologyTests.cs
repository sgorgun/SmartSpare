using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Contracts;

namespace SmartSpare.Topology.Tests;

/// <summary>
/// The decision round trip of the services topology (#14, STAGE_8_PLAN 6, PR 8i): an accepted transfer recommendation's
/// <see cref="TransferRequested"/> leaves the Forecasting service's outbox over RabbitMQ; the Inventory service, on its own
/// login, creates and approves the transfer and answers <c>TransferApproved</c>, which the Forecasting service consumes: the
/// recommendation then names its transfer order.
/// </summary>
[Trait("Category", "Topology")]
[Collection(TopologyGroup.Name)]
public sealed class RecommendationTopologyTests(TopologyFixture topology)
{
    private readonly string _tag = "RT" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_accepted_transfer_crosses_to_inventory_and_its_approval_comes_back_to_forecasting_over_rabbitmq()
    {
        var planner = await topology.CreateUserAsync("topo.rec.planner", [AppRoles.InventoryPlanner]);
        // A JD part stocked at KLP (50) and PNV (none), known to Forecasting's part copy; an accepted recommendation to move 3.
        var part = await topology.ScalarAsync<long>(
            $"""
            WITH part AS (
                INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
                SELECT b.id, '{_tag}-FLT', 'Topology recommendation part', c.id, u.id, 4.20
                FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
                WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'
                RETURNING id, brand_id, oem_part_number),
            stocked AS (
                INSERT INTO inventory.warehouse_part (warehouse_id, part_id)
                SELECT w.id, p.id FROM part p, inventory.warehouse w WHERE w.code IN ('KLP', 'PNV')
                RETURNING warehouse_id, part_id),
            opening AS (
                INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note)
                SELECT now() - interval '1 minute', s.warehouse_id, s.part_id, 'OPENING_BALANCE', 50, 4.20, 'Topology stock'
                FROM stocked s JOIN inventory.warehouse w ON w.id = s.warehouse_id AND w.code = 'KLP'
                RETURNING part_id),
            copy AS (
                INSERT INTO forecast.part_snapshot (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
                SELECT p.id, p.brand_id, 'JD', p.oem_part_number, 'Topology recommendation part', 'pcs', true, now() FROM part p
                RETURNING part_id)
            SELECT part_id FROM copy
            """);
        var klp = await topology.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        var pnv = await topology.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'PNV'");
        var recommendation = await topology.ScalarAsync<long>(
            """
            WITH run AS (
                INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at, finished_at)
                VALUES ('succeeded', 12, date_trunc('week', now())::date, 'scheduler', now(), now()) RETURNING id)
            INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, base_demand_qty, maintenance_demand_qty,
                lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur,
                status, final_qty, decided_by, decided_at)
            SELECT run.id, 'transfer', @pnv, @part, @klp, 3, 0, 0, 0, 0, 0, -3, 3, 10, 'accepted', 3, @planner, now() FROM run
            RETURNING id
            """,
            ("pnv", pnv), ("part", part), ("klp", klp), ("planner", planner));

        // The decision endpoint writes this event in the decision's transaction; here it is written as its unit of work does.
        var message = IntegrationEventSerializer.ToOutboxMessage(new TransferRequested(recommendation, klp, pnv, part, 3, 3, null, planner, DateTimeOffset.UtcNow));
        await topology.ScalarAsync<int>(
            "INSERT INTO forecast.outbox_message (id, occurred_at, type, payload) VALUES (@id, @at, @type, @payload::jsonb) RETURNING 1",
            ("id", message.Id), ("at", message.OccurredAt), ("type", message.Type), ("payload", message.Payload));

        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (await topology.ScalarAsync<long>("SELECT coalesce(transfer_order_id, 0) FROM forecast.recommendation WHERE id = @r", ("r", recommendation)) == 0
               && DateTime.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), Ct);
        }

        var order = await topology.ScalarAsync<long>("SELECT coalesce(transfer_order_id, 0) FROM forecast.recommendation WHERE id = @r", ("r", recommendation));
        order.ShouldBeGreaterThan(0, "TransferApproved came back to the Forecasting service within 30 s");
        (await topology.ScalarAsync<string>("SELECT status::text FROM inventory.transfer_order WHERE id = @o AND recommendation_id = @r", ("o", order), ("r", recommendation)))
            .ShouldBe("approved", "the Inventory service created and approved the transfer of the recommendation on its own login");
        (await topology.ScalarAsync<decimal>(
                "SELECT reserved_qty FROM inventory.stock_balance WHERE warehouse_id = @klp AND part_id = @part", ("klp", klp), ("part", part)))
            .ShouldBe(3, "the donor holds the stock");
    }
}
