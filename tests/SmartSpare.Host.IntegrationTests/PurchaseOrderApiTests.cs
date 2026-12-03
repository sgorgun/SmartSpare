using System.Net;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Infrastructure.Messaging.Outbox;
using Microsoft.Extensions.DependencyInjection;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using Npgsql;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Host.IntegrationTests.Support;
using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// Purchase orders of PR 7o1b (STAGE_7_PLAN 5.1 and 14.12): a draft with lines priced from the supplier's list and
/// checked against its terms, the decision stored at submit, an automatic release that records no approver, a line price
/// that never changes silently, and the active supplier and hub (plan 4.1). The database repeats every rule.
/// </summary>
[Trait("Category", "Integration")]
[Collection(IdentityDatabaseGroup.Name)]
public sealed class PurchaseOrderApiTests(IdentityDatabaseFixture database) : IAsyncLifetime
{
    private const short ArchivedHub = 32_001;

    private static readonly TestUser Planner = TestUser.Create("po.planner", [AppRoles.InventoryPlanner]);
    private static readonly TestUser Keeper = TestUser.Create("po.keeper", [AppRoles.WarehouseKeeper]);
    private static readonly TestUser Sponsor = TestUser.Create("po.sponsor", [AppRoles.Sponsor]);
    private static readonly TestUser Admin = TestUser.Create("po.admin", [AppRoles.Administrator]);   // receives at every hub

    private readonly string _tag = "PO" + Convert.ToHexString(RandomNumberGenerator.GetBytes(3));
    private readonly long _oil = -RandomNumberGenerator.GetInt32(1_000_000, 2_000_000);
    private readonly long _filter = -RandomNumberGenerator.GetInt32(2_000_001, 3_000_000);
    private readonly long _inactive = -RandomNumberGenerator.GetInt32(3_000_001, 4_000_000);
    private readonly long _notOffered = -RandomNumberGenerator.GetInt32(4_000_001, 5_000_000);

    /// <summary>A hub code of letters only for this test run (warehouse codes are ^[A-Z]{3,10}$).</summary>
    private string LaggingHub => "LAG" + new string([.. _tag[2..].Select(c => char.IsAsciiDigit(c) ? (char)('G' + (c - '0')) : c)]);

    private HostFactory _host = null!;
    private short _jd;
    private TestUser JdManager = null!;   // one user per test: TestUser.Create gives a new id each call
    private int _supplier;
    private int _plnSupplier;
    private short _hub;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _host = new HostFactory { ConnectionString = database.ApiConnectionString };
        _hub = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'KLP'");
        _jd = (await database.BrandIdsAsync("JD")).Single();
        JdManager = TestUser.Create("po.jd.manager", [AppRoles.BrandManager], brands: [_jd]);
        // Procurement's brand copy (#53): the brand scope of approvals compares brand ids.
        await database.ExecuteAsync(
            "INSERT INTO procurement.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at) SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ON CONFLICT (brand_id) DO NOTHING");
        await database.ExecuteAsync(
            """
            -- The released parts exist in the real catalogue too: Inventory's expected receipts refer to it (PR 7p2).
            INSERT INTO catalog.part (id, brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
            OVERRIDING SYSTEM VALUE
            SELECT x.id, b.id, @tag || x.suffix, x.description, c.id, u.id, 1
            FROM (VALUES (@oil, '-OIL', 'Engine oil'), (@filter, '-FLT', 'Oil filter')) AS x (id, suffix, description),
                 catalog.brand b, ref.part_category c, ref.unit_of_measure u
            WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS';
            INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at) VALUES
                (@oil, 'JD', @tag || '-OIL', 'Engine oil', true, now()),
                (@filter, 'JD', @tag || '-FLT', 'Oil filter', true, now()),
                (@inactive, 'JD', @tag || '-OLD', 'Withdrawn part', true, now()),
                (@other, 'JD', @tag || '-NONE', 'Part nobody offers here', true, now());
            INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days, currency_code) VALUES
                ('E-' || @tag, 'Euro ' || @tag, 'DE', 20, 'EUR'), ('Z-' || @tag, 'Zloty ' || @tag, 'PL', 20, 'PLN');
            INSERT INTO procurement.supplier_part (supplier_id, part_id, moq, pack_size, lead_time_days)
            SELECT s.id, p.part, p.moq, p.pack, 14 FROM procurement.supplier s,
                (VALUES (@oil, 20::numeric, 20::numeric), (@filter, 1, 1), (@inactive, 1, 1)) AS p (part, moq, pack)
            WHERE s.code IN ('E-' || @tag, 'Z-' || @tag);
            INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
            SELECT sp.id, current_date - 10, CASE WHEN sp.part_id = @oil THEN 46.00 ELSE 3.10 END, s.currency_code
            FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id
            WHERE s.code IN ('E-' || @tag, 'Z-' || @tag);
            -- The part was offered while active and withdrawn from the catalogue afterwards.
            UPDATE procurement.part_snapshot SET is_active = false WHERE part_id = @inactive;
            INSERT INTO procurement.warehouse_snapshot (warehouse_id, code, name, is_archived, source_occurred_at)
            VALUES (@archived, 'ARCHPO', 'Archived hub', true, now()) ON CONFLICT (warehouse_id) DO NOTHING;
            """,
            ("oil", _oil), ("filter", _filter), ("inactive", _inactive), ("other", _notOffered), ("tag", _tag), ("archived", ArchivedHub));
        _supplier = await database.ScalarAsync<int>("SELECT id FROM procurement.supplier WHERE code = 'E-' || @tag", ("tag", _tag));
        _plnSupplier = await database.ScalarAsync<int>("SELECT id FROM procurement.supplier WHERE code = 'Z-' || @tag", ("tag", _tag));
    }

    public async ValueTask DisposeAsync()
    {
        // Stop the host first: its outbox dispatcher could still deliver a PurchaseOrderReleased, and Inventory would add an
        // expected receipt for a test part between the deletes below (STAGE_7_PLAN 12.1, found on #322's CI).
        await _host.DisposeAsync();
        var lagging = await database.ScalarAsync<short[]>("SELECT coalesce(array_agg(id), '{}') FROM inventory.warehouse WHERE code = @c", ("c", LaggingHub));
        await database.ExecuteAsync(
            """
            -- Lines of released orders never change (trg_po_line_validate); the test's own rows go with it off for this transaction.
            DELETE FROM inventory.expected_receipt WHERE part_id IN (@oil, @filter, @inactive, @other);
            DELETE FROM inventory.expected_receipt_order WHERE purchase_order_id IN (SELECT id FROM procurement.purchase_order WHERE supplier_id IN (@s, @z));
            -- Posted receipts are final (ADR 0031); the test's own go with the finality triggers off for this transaction.
            ALTER TABLE procurement.goods_receipt_line DISABLE TRIGGER trg_goods_receipt_line_final;
            ALTER TABLE procurement.goods_receipt DISABLE TRIGGER trg_goods_receipt_final;
            DELETE FROM procurement.goods_receipt_line WHERE goods_receipt_id IN (SELECT id FROM procurement.goods_receipt WHERE supplier_id IN (@s, @z));
            DELETE FROM procurement.goods_receipt WHERE supplier_id IN (@s, @z);
            ALTER TABLE procurement.goods_receipt ENABLE TRIGGER trg_goods_receipt_final;
            ALTER TABLE procurement.goods_receipt_line ENABLE TRIGGER trg_goods_receipt_line_final;
            ALTER TABLE procurement.purchase_order_line DISABLE TRIGGER trg_po_line_validate;
            DELETE FROM procurement.purchase_order_line WHERE purchase_order_id IN (SELECT id FROM procurement.purchase_order WHERE supplier_id IN (@s, @z));
            ALTER TABLE procurement.purchase_order_line ENABLE TRIGGER trg_po_line_validate;
            DELETE FROM procurement.purchase_order WHERE supplier_id IN (@s, @z);
            ALTER TABLE procurement.supplier_price DISABLE TRIGGER trg_supplier_price_immutable;
            DELETE FROM procurement.supplier_price WHERE supplier_part_id IN (SELECT id FROM procurement.supplier_part WHERE supplier_id IN (@s, @z));
            ALTER TABLE procurement.supplier_price ENABLE TRIGGER trg_supplier_price_immutable;
            DELETE FROM procurement.supplier_part WHERE supplier_id IN (@s, @z);
            DELETE FROM procurement.supplier WHERE id IN (@s, @z);
            DELETE FROM procurement.part_snapshot WHERE part_id IN (@oil, @filter, @inactive, @other);
            -- A received part has ledger rows, which are append-only: it stays (a negative id no other test uses).
            DELETE FROM catalog.part p WHERE p.id IN (@oil, @filter) AND NOT EXISTS (SELECT 1 FROM inventory.stock_movement m WHERE m.part_id = p.id)
                AND NOT EXISTS (SELECT 1 FROM inventory.stock_balance b WHERE b.part_id = p.id);
            DELETE FROM procurement.warehouse_snapshot WHERE code = @lag OR warehouse_id = @archived;
            DELETE FROM inventory.warehouse WHERE code = @lag;
            """,
            ("s", _supplier), ("z", _plnSupplier), ("oil", _oil), ("filter", _filter), ("inactive", _inactive), ("other", _notOffered), ("lag", LaggingHub), ("archived", ArchivedHub));

        // Every module's copy of the deleted parts and hub (Fleet's and Forecasting's too), found in the catalogue (12.1 F6).
        await CopyLeakGuard.RemoveCopiesAsync(database.MigratorConnectionString, "part_id", [_oil, _filter], Ct);
        await CopyLeakGuard.RemoveCopiesAsync(database.MigratorConnectionString, "warehouse_id", [.. lagging.Select(h => (long)h)], Ct);
    }

    [Fact]
    public async Task A_draft_prices_its_lines_from_the_suppliers_list_in_the_suppliers_currency()
    {
        var order = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20), new(_filter, 3)]));

        order.Order.Status.ShouldBe(PurchaseOrderStatuses.Draft);
        order.Order.Number.ShouldStartWith("PO-");
        order.Order.CurrencyCode.ShouldBe("EUR");
        order.Order.TotalAmount.ShouldBe(20 * 46.00m + 3 * 3.10m);
        order.Lines.Select(l => (l.OemPartNumber, l.UnitPrice)).ShouldBe([($"{_tag}-OIL", 46.00m), ($"{_tag}-FLT", 3.10m)], ignoreOrder: true);
        order.Order.ApprovalRequired.ShouldBeNull("decided only at submit (14.12)");
    }

    [Fact]
    public async Task A_line_breaking_the_suppliers_rules_is_refused_with_the_databases_words()
    {
        var api = await RefusedAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 7)]));
        api.Code.ShouldBe("SS400");
        api.Detail.ShouldBe($"Part {_tag}-OIL: 7 violates the supplier's terms (minimum 20, pack size 20). Nearest valid quantity: 20.");

        // The trigger answers a writer past the endpoint with the same sentence.
        var db = await DatabaseErrorAsync(
            """
            WITH o AS (INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by, currency_code) VALUES (@s, @h, @u, 'EUR') RETURNING id)
            INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity) SELECT o.id, @oil, 7 FROM o
            """,
            ("s", _supplier), ("h", _hub), ("u", Planner.Id), ("oil", _oil));
        db.Code.ShouldBe(api.Code);
        db.Description.ShouldBe(api.Detail);

        (await RefusedAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_notOffered, 1)]))).Code.ShouldBe("SS401");
        var inactive = await RefusedAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_inactive, 1)]));
        inactive.Code.ShouldBe("SS500");
        inactive.Detail.ShouldBe($"The part {_tag}-OLD is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_archived_hub_or_supplier_gets_no_new_order()
    {
        var hub = await RefusedAsync(new CreatePurchaseOrderRequest(_supplier, ArchivedHub, false, null));
        hub.Code.ShouldBe("SS500");
        hub.Detail.ShouldBe("The warehouse ARCHPO is archived and cannot be chosen.");

        await database.ExecuteAsync("UPDATE procurement.supplier SET is_archived = true, archived_at = now() WHERE id = @s", ("s", _plnSupplier));
        var supplier = await RefusedAsync(new CreatePurchaseOrderRequest(_plnSupplier, _hub, false, null));
        supplier.Code.ShouldBe("SS500");
        supplier.Detail.ShouldBe($"The supplier Z-{_tag} is archived and cannot be chosen.");
    }

    [Fact]
    public async Task An_order_at_or_below_the_threshold_is_released_at_submit_without_an_approver()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));

        var released = await SubmitAsync(draft.Order.Id);

        released.Order.Status.ShouldBe(PurchaseOrderStatuses.Approved);
        released.Order.ApprovalRequired.ShouldBe(false);
        released.Order.ReleaseKind.ShouldBe(ReleaseKinds.AutoBelowThreshold);
        released.Order.ReleaseNote.ShouldBe("Released automatically: below the EUR threshold");
        released.Order.ExpectedArrivalDate.ShouldBe(DateOnly.FromDateTime(DateTime.UtcNow).AddDays(14));
        // Owner, 30 November 2026 (14.12 item 8): a release is not an approval, so no approver is recorded.
        (await database.ScalarAsync<bool>(
            "SELECT approved_by IS NULL AND approved_at IS NULL AND released_by = @u FROM procurement.purchase_order WHERE id = @id",
            ("u", Planner.Id), ("id", released.Order.Id))).ShouldBeTrue();
    }

    [Fact]
    public async Task An_order_above_the_threshold_waits_for_approval_and_keeps_that_decision()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 200)]));

        var pending = await SubmitAsync(draft.Order.Id);

        pending.Order.Status.ShouldBe(PurchaseOrderStatuses.PendingApproval);
        pending.Order.ApprovalRequired.ShouldBe(true);
        pending.Order.ReleaseKind.ShouldBeNull();

        // A later threshold change never affects a submitted order (14.12 item 2).
        await database.ExecuteAsync("UPDATE procurement.approval_threshold SET amount = 100000 WHERE currency_code = 'EUR'");
        try
        {
            (await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{pending.Order.Id}")).Order.ApprovalRequired.ShouldBe(true);
        }
        finally
        {
            await database.ExecuteAsync("UPDATE procurement.approval_threshold SET amount = 5000 WHERE currency_code = 'EUR'");
        }
    }

    [Fact]
    public async Task A_currency_without_a_threshold_always_waits_for_approval()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_plnSupplier, _hub, false, null, [new(_filter, 1)]));

        var pending = await SubmitAsync(draft.Order.Id);

        pending.Order.CurrencyCode.ShouldBe("PLN");
        pending.Order.Status.ShouldBe(PurchaseOrderStatuses.PendingApproval, "no FX conversion: a tiny PLN order still needs approval (14.12)");
        pending.Order.ApprovalRequired.ShouldBe(true);
    }

    [Fact]
    public async Task A_line_keeps_its_price_when_the_list_changes_and_only_a_draft_changes()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        await database.ExecuteAsync(
            """
            INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
            SELECT sp.id, current_date, 50.00, 'EUR' FROM procurement.supplier_part sp WHERE sp.supplier_id = @s AND sp.part_id = @oil
            """,
            ("s", _supplier), ("oil", _oil));

        var changed = await LinesAsync(draft.Order.Id, [new(_oil, 40), new(_filter, 2)]);

        changed.Lines.Single(l => l.PartId == _oil).ShouldSatisfyAllConditions(
            l => l.Quantity.ShouldBe(40),
            l => l.UnitPrice.ShouldBe(46.00m, "a line's price is fixed when it is created and never refreshed silently (ADR 0030)"));

        await SubmitAsync(draft.Order.Id);
        using var late = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/lines",
            new ReplacePurchaseOrderLinesRequest([new(_oil, 60)]), Planner);
        late.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await Problem.ReadAsync(late)).Code.ShouldBe("SS300");
    }

    [Fact]
    public async Task Every_role_reads_orders_and_only_a_buyer_creates_them()
    {
        var order = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));

        using (var keeper = await SendAsync(HttpMethod.Post, "/api/v1/procurement/purchase-orders",
                   new CreatePurchaseOrderRequest(_supplier, _hub, false, null), Keeper))
        {
            keeper.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var list = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/purchase-orders?supplierId={_supplier}&status=draft", null, Keeper);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await list.Content.ReadFromJsonAsync<PagedResponse<PurchaseOrderSummary>>(Ct))!.Items.ShouldContain(o => o.Id == order.Order.Id);
    }


    [Fact]
    public async Task An_order_above_the_threshold_is_approved_by_someone_else_within_scope_with_if_match()
    {
        // The JD manager both creates and may approve JD orders: four-eyes refuses the own order (14.12 item 4).
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 200)]), JdManager);
        var pending = await SubmitAsync(draft.Order.Id, JdManager);
        pending.AllowedActions.ShouldNotBeNull().ShouldNotContain(PurchaseOrderActions.Approve, "the author never sees Approve");
        pending.ApproveBlockedBy.ShouldBe($"Four-eyes rule: purchase order {pending.Order.Number} must be approved by someone other than its author.");

        using (var own = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/approve", null, JdManager, pending.Order.Version))
        {
            own.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Problem.ReadAsync(own)).Code.ShouldBe("SS301");
        }

        using (var noVersion = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/approve", null, Sponsor))
        {
            noVersion.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await Problem.ReadAsync(noVersion)).Code.ShouldBe("Procurement.VersionRequired");
        }

        var forSponsor = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", Sponsor);
        forSponsor.AllowedActions.ShouldNotBeNull().ShouldContain(PurchaseOrderActions.Approve);
        forSponsor.ApproveBlockedBy.ShouldBeNull("another approver within scope may approve");
        var approved = await StepAsync(draft.Order.Id, "approve", null, Sponsor, forSponsor.Order.Version);
        approved.Order.Status.ShouldBe(PurchaseOrderStatuses.Approved);
        approved.Order.ReleaseKind.ShouldBe(ReleaseKinds.Approved);

        // A second approval with the version read before: 409, never a double approval (14.12 item 6).
        using var second = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/approve", null, Sponsor, forSponsor.Order.Version);
        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await database.ScalarAsync<long>(
            "SELECT count(*) FROM audit.audit_log WHERE table_name = 'procurement.purchase_order' AND record_id = @id AND new_values ->> 'release_kind' = 'APPROVED'",
            ("id", draft.Order.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)))).ShouldBe(1);
    }

    [Fact]
    public async Task The_part_picker_offers_exactly_what_a_new_line_accepts()
    {
        // PR 7r2: active parts by active part suppliers, priced today in the supplier's currency; the withdrawn part and an
        // archived part supplier are left out, as a new line refuses them (SS500).
        await database.ExecuteAsync(
            "UPDATE procurement.supplier_part SET is_archived = true, archived_at = now() WHERE supplier_id = @s AND part_id = @filter",
            ("s", _supplier), ("filter", _filter));

        var offered = await GetAsync<List<OrderablePart>>($"/api/v1/procurement/suppliers/{_supplier}/orderable-parts");

        offered.Select(p => p.PartId).ShouldBe([_oil]);
        offered.Single().ShouldBe(new OrderablePart(_oil, "JD", $"{_tag}-OIL", "Engine oil", null, 20, 20, 46.00m, "EUR", 14, false));
        foreach (var refused in new[] { _filter, _inactive })
        {
            (await RefusedAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(refused, 1)]))).Code.ShouldBe("SS500");
        }

        (await GetAsync<List<OrderablePart>>($"/api/v1/procurement/suppliers/{_plnSupplier}/orderable-parts"))
            .Select(p => (p.PartId, p.CurrencyCode)).ShouldBe([(_filter, "PLN"), (_oil, "PLN")], ignoreOrder: true);
        using (var keeper = await SendAsync(HttpMethod.Get, $"/api/v1/procurement/suppliers/{_supplier}/orderable-parts", null, Keeper))
        {
            keeper.StatusCode.ShouldBe(HttpStatusCode.Forbidden, "only a buyer picks parts for an order");
        }

        using var missing = await SendAsync(HttpMethod.Get, "/api/v1/procurement/suppliers/999999/orderable-parts", null, Planner);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Approve_blocked_by_names_four_eyes_for_the_author_scope_for_an_approver_and_nothing_for_others()
    {
        // Plan 14.16 item 2, confirmed by the product owner on 1 December 2026: the three cases end to end.
        await database.ExecuteAsync("UPDATE procurement.part_snapshot SET brand_code = 'CLAAS' WHERE part_id = @p", ("p", _filter));
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 200), new(_filter, 1)]));
        var pending = await SubmitAsync(draft.Order.Id);
        pending.Order.Status.ShouldBe(PurchaseOrderStatuses.PendingApproval);

        // 1. The author, here a planner who holds no approve right: still the four-eyes sentence.
        pending.ApproveBlockedBy.ShouldBe($"Four-eyes rule: purchase order {pending.Order.Number} must be approved by someone other than its author.");

        // 2. Not an approver and not the author: nothing to explain.
        var forKeeper = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", Keeper);
        forKeeper.ApproveBlockedBy.ShouldBeNull();
        forKeeper.AllowedActions.ShouldNotBeNull().ShouldNotContain(PurchaseOrderActions.Approve);

        // 3. An approver whose brands do not cover every line (a CLAAS line, a JD manager): the brand-scope sentence.
        var forJd = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", JdManager);
        forJd.ApproveBlockedBy.ShouldBe("Every part of the purchase order must belong to one of your brands.");

        // An approver in scope who is not the author: approve is offered and nothing blocks it.
        var forSponsor = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", Sponsor);
        forSponsor.ApproveBlockedBy.ShouldBeNull();
        forSponsor.AllowedActions.ShouldNotBeNull().ShouldContain(PurchaseOrderActions.Approve);
    }

    [Fact]
    public async Task A_brand_manager_approves_and_cancels_only_orders_of_their_brands()
    {
        await database.ExecuteAsync("UPDATE procurement.part_snapshot SET brand_code = 'CLAAS' WHERE part_id = @p", ("p", _filter));
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 200), new(_filter, 1)]));
        var pending = await SubmitAsync(draft.Order.Id);

        var view = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", JdManager);
        view.AllowedActions.ShouldNotBeNull().ShouldBeEmpty("a CLAAS line takes the order out of the JD manager's scope");
        view.ApproveBlockedBy.ShouldBe("Every part of the purchase order must belong to one of your brands.", "the words of the refusal below");
        using var approve = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/approve", null, JdManager, pending.Order.Version);
        approve.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await Problem.ReadAsync(approve)).Detail.ShouldBe("Every part of the purchase order must belong to one of your brands.");
        using var cancel = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/cancel",
            new PurchaseOrderReasonRequest("Not mine"), JdManager, pending.Order.Version);
        cancel.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Return_to_draft_clears_the_release_and_resubmission_decides_again()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        var released = await SubmitAsync(draft.Order.Id);
        released.Order.ReleaseKind.ShouldBe(ReleaseKinds.AutoBelowThreshold);

        var returned = await StepAsync(draft.Order.Id, "return-to-draft", new PurchaseOrderReasonRequest("Add the spring order"), Sponsor, released.Order.Version);

        returned.Order.Status.ShouldBe(PurchaseOrderStatuses.Draft);
        returned.Order.ApprovalRequired.ShouldBeNull("the decision of submit is cleared (14.12 item 5)");
        returned.Order.ReleaseKind.ShouldBeNull();
        (await database.ScalarAsync<bool>(
            "SELECT released_by IS NULL AND approved_by IS NULL AND expected_arrival_date IS NULL FROM procurement.purchase_order WHERE id = @id",
            ("id", draft.Order.Id))).ShouldBeTrue();

        await LinesAsync(draft.Order.Id, [new(_oil, 200)]);
        var resubmitted = await SubmitAsync(draft.Order.Id);
        resubmitted.Order.Status.ShouldBe(PurchaseOrderStatuses.PendingApproval, "the larger order is decided again: it now needs approval");
    }

    [Fact]
    public async Task Each_release_return_and_cancel_writes_its_event_with_the_new_revision()
    {
        // 14.14: the events Inventory keeps its expected receipts from, ordered by the order's revision.
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        var released = await SubmitAsync(draft.Order.Id);
        var returned = await StepAsync(draft.Order.Id, "return-to-draft", new PurchaseOrderReasonRequest("Add a line"), Sponsor, released.Order.Version);
        await LinesAsync(draft.Order.Id, [new(_oil, 40)]);
        var again = await SubmitAsync(draft.Order.Id);
        await StepAsync(draft.Order.Id, "cancel", new PurchaseOrderReasonRequest("Supplier cannot deliver"), Sponsor, again.Order.Version);

        (await EventsAsync(draft.Order.Id)).ShouldBe(
            "PurchaseOrderReleased 20, PurchaseOrderReturnedToDraft, PurchaseOrderReleased 40, PurchaseOrderCancelled");
        (await RevisionsInOrderAsync(draft.Order.Id)).ShouldBeTrue("each event carries its own revision, the newest the order's");
        returned.Order.Status.ShouldBe(PurchaseOrderStatuses.Draft);
    }

    [Fact]
    public async Task Inventory_expects_the_receipts_of_a_released_order_until_it_returns_to_draft()
    {
        // PR 7p2 (X13): the events travel through the outbox to Inventory's consumers, as in production.
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        var released = await SubmitAsync(draft.Order.Id);

        await EventuallyAsync(() => database.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = @id AND warehouse_id = @hub AND part_id = @oil AND open_qty = 20)",
            ("id", draft.Order.Id), ("hub", _hub), ("oil", _oil)), () => OutboxStateAsync(draft.Order.Id));
        (await database.ScalarAsync<int>("SELECT revision FROM inventory.expected_receipt_order WHERE purchase_order_id = @id", ("id", draft.Order.Id)))
            .ShouldBe(await database.ScalarAsync<int>("SELECT revision FROM procurement.purchase_order WHERE id = @id", ("id", draft.Order.Id)));

        await StepAsync(draft.Order.Id, "return-to-draft", new PurchaseOrderReasonRequest("Add a line"), Sponsor, released.Order.Version);

        await EventuallyAsync(() => database.ScalarAsync<bool>(
            "SELECT NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = @id)"
            + " AND (SELECT NOT is_open FROM inventory.expected_receipt_order WHERE purchase_order_id = @id)",
            ("id", draft.Order.Id)));
    }

    [Fact]
    public async Task A_release_for_a_hub_Inventory_archived_is_parked_once_with_its_reason_never_retried()
    {
        // ADR 0029 amendment 4: Procurement's warehouse copy still says the hub is active (the event-lag window).
        var code = LaggingHub;
        var hub = await database.ScalarAsync<short>(
            """
            WITH w AS (INSERT INTO inventory.warehouse (code, name, city, is_archived, archived_at) VALUES (@code, 'Lagging hub', 'Test', true, now()) RETURNING id, code)
            INSERT INTO procurement.warehouse_snapshot (warehouse_id, code, name, is_archived, source_occurred_at)
            SELECT id, code, 'Lagging hub', false, 'epoch' FROM w RETURNING warehouse_id
            """,
            ("code", code));
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, hub, false, null, [new(_oil, 20)]));
        await SubmitAsync(draft.Order.Id);

        await EventuallyAsync(() => database.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM inventory.v_refused_expected_receipt WHERE purchase_order_id = @id)", ("id", draft.Order.Id)),
            () => OutboxStateAsync(draft.Order.Id));

        (await database.ScalarAsync<string>("SELECT refused_reason FROM inventory.expected_receipt_order WHERE purchase_order_id = @id", ("id", draft.Order.Id)))
            .ShouldBe($"The warehouse {code} is archived and cannot be chosen.");
        (await database.ScalarAsync<bool>("SELECT NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = @id)", ("id", draft.Order.Id)))
            .ShouldBeTrue("nothing is expected at an archived hub");
        (await database.ScalarAsync<bool>(
            "SELECT processed_at IS NOT NULL AND attempts = 0 AND exhausted_at IS NULL FROM procurement.outbox_message"
            + " WHERE (payload ->> 'purchaseOrderId')::bigint = @id AND type LIKE '%.PurchaseOrderReleased,%'", ("id", draft.Order.Id)))
            .ShouldBeTrue("the refusal is a recorded fact: delivered once, not retried or parked as an error");
    }

    [Fact]
    public async Task A_goods_receipt_reduces_the_open_quantity_and_moves_the_order_to_partially_received_then_received()
    {
        // ADR 0031, STAGE_7_PLAN 14.15: two receipts at the keeper's hub; each raises the order revision and is published.
        var order = await ReleasedAsync(40);
        var keeper = TestUser.Create("po.klp.keeper", [AppRoles.WarehouseKeeper], warehouse: _hub);
        var open = await GetAsync<List<ReceivableOrderLine>>($"/api/v1/procurement/goods-receipts/receivable-lines?supplierId={_supplier}&warehouseId={_hub}", keeper);
        var line = open.ShouldHaveSingleItem();
        line.PurchaseOrderId.ShouldBe(order.Order.Id);
        line.OpenQty.ShouldBe(40);

        var first = await ReceiveAsync(keeper, new PostGoodsReceiptRequest(_supplier, _hub, "DN-1", [new(line.PurchaseOrderLineId, 15)]));
        first.Receipt.Number.ShouldStartWith("GR-");
        first.Lines.ShouldHaveSingleItem().UnitCost.ShouldBe(46.00m);
        var partial = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{order.Order.Id}");
        partial.Order.Status.ShouldBe(PurchaseOrderStatuses.PartiallyReceived);
        partial.Lines.Single().ReceivedQty.ShouldBe(15);

        await ReceiveAsync(keeper, new PostGoodsReceiptRequest(_supplier, _hub, null, [new(line.PurchaseOrderLineId, 25)]));
        (await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{order.Order.Id}")).Order.Status.ShouldBe(PurchaseOrderStatuses.Received);

        var revision = await database.ScalarAsync<int>("SELECT revision FROM procurement.purchase_order WHERE id = @id", ("id", order.Order.Id));
        (await database.ScalarAsync<string>(
            "SELECT string_agg(coalesce(((payload -> 'orders' -> 0 -> 'openLines' -> 0 ->> 'openQuantity')::numeric)::int, 0) || '@' || (payload -> 'orders' -> 0 ->> 'revision'), ', '"
            + " ORDER BY (payload -> 'orders' -> 0 ->> 'revision')::int) FROM procurement.outbox_message"
            + " WHERE type LIKE '%.GoodsReceiptPosted,%' AND (payload -> 'orders' -> 0 ->> 'purchaseOrderId')::bigint = @id", ("id", order.Order.Id)))
            .ShouldBe($"25@{revision - 1}, 0@{revision}", "each receipt raises the revision, also when the status stays partially received");
    }

    [Fact]
    public async Task Inventory_posts_each_receipt_line_once_into_stock_and_follows_the_order_state()
    {
        // PR 7q2 (ADR 0031 decisions 6 and 7): GoodsReceiptPosted reaches Inventory through the outbox, as in production.
        var order = await ReleasedAsync(40);
        var lineId = order.Lines.Single().Id;
        var onHand = "SELECT coalesce((SELECT on_hand_qty FROM inventory.stock_balance WHERE warehouse_id = @h AND part_id = @p), 0)";
        var before = await database.ScalarAsync<decimal>(onHand, ("h", _hub), ("p", _oil));

        var receipt = await ReceiveAsync(Admin, new PostGoodsReceiptRequest(_supplier, _hub, "DN-7Q2", [new(lineId, 15)]));

        await EventuallyAsync(() => database.ScalarAsync<bool>(
            "SELECT EXISTS (SELECT 1 FROM inventory.goods_receipt_posting WHERE goods_receipt_id = @r)", ("r", receipt.Receipt.Id)),
            () => OutboxStateAsync(order.Order.Id));
        (await database.ScalarAsync<decimal>(onHand, ("h", _hub), ("p", _oil))).ShouldBe(before + 15);
        (await database.ScalarAsync<string>(
                "SELECT m.movement_type_code || ' ' || m.quantity::int || ' ' || m.external_doc_ref FROM inventory.stock_movement m"
                + " WHERE m.purchase_order_line_id = @l", ("l", lineId)))
            .ShouldBe($"RECEIPT_PO 15 {receipt.Receipt.Number}");
        (await database.ScalarAsync<bool>(
                "SELECT e.open_qty = 25 AND o.revision = (SELECT revision FROM procurement.purchase_order WHERE id = @o)"
                + " FROM inventory.expected_receipt e JOIN inventory.expected_receipt_order o ON o.purchase_order_id = e.purchase_order_id"
                + " WHERE e.purchase_order_line_id = @l", ("o", order.Order.Id), ("l", lineId)))
            .ShouldBeTrue("the order's state after the receipt replaces its expected receipts");

        // Delivered again under another message id (the inbox cannot recognise it): the posting key keeps it to one movement.
        var type = await database.ScalarAsync<string>(
            "SELECT type FROM procurement.outbox_message WHERE type LIKE '%.GoodsReceiptPosted,%' AND (payload ->> 'goodsReceiptId')::bigint = @r",
            ("r", receipt.Receipt.Id));
        var payload = await database.ScalarAsync<string>(
            "SELECT payload::text FROM procurement.outbox_message WHERE type = @t AND (payload ->> 'goodsReceiptId')::bigint = @r",
            ("t", type), ("r", receipt.Receipt.Id));
        var posted = (GoodsReceiptPosted)IntegrationEventSerializer.Deserialize(type, payload);
        await using (var scope = _host.Services.CreateAsyncScope())
        {
            var consumer = scope.ServiceProvider.GetServices<IIntegrationEventConsumer<GoodsReceiptPosted>>().ShouldHaveSingleItem();
            (await IntegrationEventDelivery.DeliverAsync(scope.ServiceProvider, scope.ServiceProvider.GetRequiredService<UnitOfWorkRegistry>(), consumer, posted, Guid.NewGuid(), Ct))
                .ShouldBeTrue();
        }

        (await database.ScalarAsync<long>("SELECT count(*) FROM inventory.stock_movement WHERE purchase_order_line_id = @l", ("l", lineId))).ShouldBe(1);
        (await database.ScalarAsync<decimal>(onHand, ("h", _hub), ("p", _oil))).ShouldBe(before + 15, "a redelivery moves nothing");

        // The rest received: the order is closed in Inventory's copy.
        await ReceiveAsync(Admin, new PostGoodsReceiptRequest(_supplier, _hub, null, [new(lineId, 25)]));
        await EventuallyAsync(() => database.ScalarAsync<bool>(
            "SELECT NOT is_open AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = @o)"
            + " FROM inventory.expected_receipt_order WHERE purchase_order_id = @o", ("o", order.Order.Id)));
        (await database.ScalarAsync<decimal>(onHand, ("h", _hub), ("p", _oil))).ShouldBe(before + 40);
    }

    [Fact]
    public async Task An_over_receipt_is_refused_in_the_api_and_the_database_without_tolerance()
    {
        var order = await ReleasedAsync(20);
        var lineId = order.Lines.Single().Id;

        using var refused = await SendAsync(HttpMethod.Post, "/api/v1/procurement/goods-receipts",
            new PostGoodsReceiptRequest(_supplier, _hub, null, [new(lineId, 21)]), Admin);
        refused.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        var problem = await Problem.ReadAsync(refused);
        problem.Code.ShouldBe("SS403");
        problem.Detail.ShouldBe($"Part {_tag}-OIL: 21 exceeds the open quantity 20 of purchase order {order.Order.Number}; an over-receipt is refused.");

        // The database answers a writer past the endpoint with the same code and sentence.
        var db = await ReceiptRefusalAsync(lineId, 21);
        db.Code.ShouldBe("SS403");
        db.Description.ShouldBe(problem.Detail);
    }

    [Fact]
    public async Task Nothing_is_received_against_a_cancelled_order_or_one_returned_to_draft()
    {
        var cancelled = await ReleasedAsync(20);
        await StepAsync(cancelled.Order.Id, "cancel", new PurchaseOrderReasonRequest("Not needed"), Sponsor, cancelled.Order.Version);
        var returned = await ReleasedAsync(20);
        await StepAsync(returned.Order.Id, "return-to-draft", new PurchaseOrderReasonRequest("Change"), Sponsor, returned.Order.Version);

        foreach (var (order, words) in new[] { (cancelled, "cancelled"), (returned, "draft") })
        {
            var sentence = $"Purchase order {order.Order.Number} is {words} and cannot be received.";
            using var response = await SendAsync(HttpMethod.Post, "/api/v1/procurement/goods-receipts",
                new PostGoodsReceiptRequest(_supplier, _hub, null, [new(order.Lines.Single().Id, 1)]), Admin);
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await Problem.ReadAsync(response)).Detail.ShouldBe(sentence);
            var db = await ReceiptRefusalAsync(order.Lines.Single().Id, 1);
            db.Code.ShouldBe("SS300");
            db.Description.ShouldBe(sentence);
        }
    }

    [Fact]
    public async Task A_keeper_receives_only_at_the_own_hub_and_a_posted_receipt_is_final()
    {
        var order = await ReleasedAsync(20);
        var otherHub = await database.ScalarAsync<short>("SELECT id FROM inventory.warehouse WHERE code = 'PNV'");
        var otherKeeper = TestUser.Create("po.other.keeper", [AppRoles.WarehouseKeeper], warehouse: otherHub);
        using (var elsewhere = await SendAsync(HttpMethod.Post, "/api/v1/procurement/goods-receipts",
                   new PostGoodsReceiptRequest(_supplier, _hub, null, [new(order.Lines.Single().Id, 1)]), otherKeeper))
        {
            elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            (await Problem.ReadAsync(elsewhere)).Code.ShouldBe("SS302");
        }

        var receipt = await ReceiveAsync(Admin, new PostGoodsReceiptRequest(_supplier, _hub, null, [new(order.Lines.Single().Id, 5)]));
        var final = await DatabaseErrorAsync("UPDATE procurement.goods_receipt_line SET quantity = 4 WHERE goods_receipt_id = @r", ("r", receipt.Receipt.Id));
        final.Code.ShouldBe("SS503");
        final.Description.ShouldBe("A posted goods receipt is final: correct a wrong receipt with a stock adjustment (reason GOODS_RECEIPT_ERROR).");
        (await database.ScalarAsync<bool>(
                "SELECT EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'GOODS_RECEIPT_ERROR' AND direction = 'BOTH' AND requires_note)"))
            .ShouldBeTrue("the correction's reason is seeded in every database");
    }

    private async Task<PurchaseOrderDetails> ReleasedAsync(decimal quantity)
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, quantity)]));
        var released = await SubmitAsync(draft.Order.Id);
        released.Order.Status.ShouldBe(PurchaseOrderStatuses.Approved, "below the threshold: released at submit");
        return released;
    }

    private async Task<GoodsReceiptDetails> ReceiveAsync(TestUser user, PostGoodsReceiptRequest request)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/v1/procurement/goods-receipts", request, user);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<GoodsReceiptDetails>(Ct))!;
    }

    /// <summary>A receipt sent straight to procurement.post_goods_receipt as the administrator (receive permission, every hub).</summary>
    private Task<SharedKernel.Error> ReceiptRefusalAsync(long lineId, decimal quantity) =>
        DatabaseErrorAsync(
            "SELECT set_config('app.user_id', '00000000-0000-4000-8000-000000000011', true),"
            + " set_config('app.user_permissions', 'Procurement.PurchaseOrder.Receive,Organisation.Scope.AllHubs', true);"
            + " SELECT procurement.post_goods_receipt(@s, @h, NULL, ARRAY[@l]::bigint[], ARRAY[@q]::numeric[])",
            ("s", _supplier), ("h", _hub), ("l", lineId), ("q", quantity));

    [Fact]
    public async Task Received_goods_are_never_undone_but_a_partially_received_order_can_be_cancelled()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 40)]));
        await SubmitAsync(draft.Order.Id);
        // A receipt, as the goods receipt of 7q will post it (the owner writes past the API here).
        await database.ExecuteAsync(
            "UPDATE procurement.purchase_order_line SET received_qty = 20 WHERE purchase_order_id = @id; "
            + "UPDATE procurement.purchase_order SET status = 'partially_received' WHERE id = @id",
            ("id", draft.Order.Id));
        var partial = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", Sponsor);
        partial.Order.Status.ShouldBe(PurchaseOrderStatuses.PartiallyReceived);
        partial.AllowedActions.ShouldNotBeNull().ShouldBe([PurchaseOrderActions.Cancel]);

        using (var back = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/return-to-draft",
                   new PurchaseOrderReasonRequest("Undo"), Sponsor, partial.Order.Version))
        {
            back.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await Problem.ReadAsync(back)).Detail.ShouldBe("A purchase order with received goods cannot be returned to draft.");
        }

        var cancelled = await StepAsync(draft.Order.Id, "cancel", new PurchaseOrderReasonRequest("Rest no longer needed"), Sponsor, partial.Order.Version);

        cancelled.Order.Status.ShouldBe(PurchaseOrderStatuses.Cancelled);
        cancelled.Lines.Single().ReceivedQty.ShouldBe(20, "what was received stays received");
        (await EventsAsync(draft.Order.Id)).ShouldBe("PurchaseOrderReleased 40, PurchaseOrderCancelled");
        (await RevisionsInOrderAsync(draft.Order.Id)).ShouldBeTrue();
    }

    private Task<string> OutboxStateAsync(long id) =>
        database.ScalarAsync<string>(
            "SELECT coalesce(string_agg(type || ' processed=' || coalesce(processed_at::text, '-') || ' attempts=' || attempts || ' error=' || coalesce(error, '-'), ' | '), 'no outbox row')"
            + " FROM procurement.outbox_message WHERE (payload ->> 'purchaseOrderId')::bigint = @id",
            ("id", id));

    /// <summary>The single host delivers through the outbox dispatcher's polling interval; waits up to 30 s.</summary>
    private static async Task EventuallyAsync(Func<Task<bool>> condition, Func<Task<string>>? diagnose = null)
    {
        for (var attempt = 0; attempt < 60; attempt++)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(500, Ct);
        }

        (await condition()).ShouldBeTrue("the event reached Inventory within 30 s" + (diagnose is null ? string.Empty : ": " + await diagnose()));
    }

    /// <summary>The order's events in the outbox in revision order: the type and, for a release, the first line's open quantity.</summary>
    private Task<string> EventsAsync(long id) =>
        database.ScalarAsync<string>(
            "SELECT string_agg(substring(type from '[.]([A-Za-z]+),')"
            + " || coalesce(' ' || ((payload -> 'lines' -> 0 ->> 'openQuantity')::numeric)::int, ''), ', ' ORDER BY (payload ->> 'revision')::int)"
            + " FROM procurement.outbox_message WHERE (payload ->> 'purchaseOrderId')::bigint = @id",
            ("id", id));

    /// <summary>
    /// Whether every event of the order has its own revision and the newest is the order's; with the type sequence read in
    /// revision order (<see cref="EventsAsync"/>) this shows the revisions follow the steps.
    /// </summary>
    private Task<bool> RevisionsInOrderAsync(long id) =>
        database.ScalarAsync<bool>(
            "SELECT count(DISTINCT (payload ->> 'revision')::int) = count(*)"
            + " AND max((payload ->> 'revision')::int) = (SELECT revision FROM procurement.purchase_order WHERE id = @id)"
            + " FROM procurement.outbox_message WHERE (payload ->> 'purchaseOrderId')::bigint = @id",
            ("id", id));

    [Fact]
    public async Task A_released_order_is_exported_and_cancelling_needs_a_reason()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        var released = await SubmitAsync(draft.Order.Id);

        var exported = await StepAsync(draft.Order.Id, "export", null, Planner, released.Order.Version);
        exported.Order.Status.ShouldBe(PurchaseOrderStatuses.Exported);

        using (var noReason = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/cancel",
                   new PurchaseOrderReasonRequest(" "), Sponsor, exported.Order.Version))
        {
            noReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var cancelled = await StepAsync(draft.Order.Id, "cancel", new PurchaseOrderReasonRequest("Supplier cannot deliver"), Sponsor, exported.Order.Version);
        cancelled.Order.Status.ShouldBe(PurchaseOrderStatuses.Cancelled);
    }

    [Fact]
    public async Task The_supplier_file_exists_once_the_order_is_exported_and_lists_each_line_with_the_suppliers_number()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        var released = await SubmitAsync(draft.Order.Id);
        var path = $"/api/v1/procurement/purchase-orders/{draft.Order.Id}/export.csv";
        using (var early = await SendAsync(HttpMethod.Get, path, null, Planner))
        {
            early.StatusCode.ShouldBe(HttpStatusCode.Conflict, "a released order has not been sent to the supplier yet");
            (await early.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Ct)).GetProperty("code").GetString().ShouldBe("Procurement.NotExported");
        }

        await database.ExecuteAsync("UPDATE procurement.supplier_part SET supplier_part_number = 'SUP-' || @tag WHERE supplier_id = @s AND part_id = @oil",
            ("tag", _tag), ("s", _supplier), ("oil", _oil));
        var exported = await StepAsync(draft.Order.Id, "export", null, Planner, released.Order.Version);

        using var file = await SendAsync(HttpMethod.Get, path, null, Planner);
        file.StatusCode.ShouldBe(HttpStatusCode.OK);
        file.Content.Headers.ContentType!.MediaType.ShouldBe("text/csv");
        file.Content.Headers.ContentDisposition!.FileName!.Trim('"').ShouldBe($"{exported.Order.Number}.csv");
        var lines = (await file.Content.ReadAsStringAsync(Ct)).TrimStart('﻿').ReplaceLineEndings("\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        lines.ShouldBe(
        [
            "order_number,supplier_code,supplier_part_number,oem_part_number,description,quantity,unit_price,currency,line_amount,expected_date",
            $"{exported.Order.Number},{exported.Order.SupplierCode},SUP-{_tag},{_tag}-OIL,Engine oil,20,46.00,EUR,920.00,"
                + exported.Order.ExpectedArrivalDate!.Value.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        ]);
    }

    [Fact]
    public async Task A_changed_price_is_shown_with_both_prices_and_refreshed_only_on_request()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        await database.ExecuteAsync(
            "INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code) "
            + "SELECT sp.id, current_date, 50.00, 'EUR' FROM procurement.supplier_part sp WHERE sp.supplier_id = @s AND sp.part_id = @oil",
            ("s", _supplier), ("oil", _oil));

        var read = await GetAsync<PurchaseOrderDetails>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}", Planner);
        read.PriceChanges.ShouldNotBeNull().ShouldHaveSingleItem().ShouldBe(new PurchaseOrderPriceChange(_oil, $"{_tag}-OIL", 46.00m, 50.00m));
        read.Lines.Single().UnitPrice.ShouldBe(46.00m, "never refreshed silently");

        var refreshed = await StepAsync(draft.Order.Id, "refresh-prices", null, Planner, read.Order.Version);

        refreshed.Lines.Single().UnitPrice.ShouldBe(50.00m);
        refreshed.PriceChanges.ShouldNotBeNull().ShouldBeEmpty();
    }

    [Fact]
    public async Task The_history_of_an_order_names_the_refresh_of_prices_and_the_reason_of_a_cancel()
    {
        var draft = await CreateAsync(new CreatePurchaseOrderRequest(_supplier, _hub, false, null, [new(_oil, 20)]));
        await database.ExecuteAsync(
            "INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code) "
            + "SELECT sp.id, current_date, 50.00, 'EUR' FROM procurement.supplier_part sp WHERE sp.supplier_id = @s AND sp.part_id = @oil",
            ("s", _supplier), ("oil", _oil));
        var refreshed = await StepAsync(draft.Order.Id, "refresh-prices", null, Planner, draft.Order.Version);
        var released = await SubmitAsync(draft.Order.Id);
        await StepAsync(draft.Order.Id, "cancel", new PurchaseOrderReasonRequest("Supplier cannot deliver"), Sponsor, released.Order.Version);

        var history = await GetAsync<PagedResponse<RecordHistoryEntry>>($"/api/v1/procurement/purchase-orders/{draft.Order.Id}/history", JdManager);

        refreshed.Order.TotalAmount.ShouldBe(1000.00m);
        history.Items[0].Reason.ShouldBe("Supplier cannot deliver", "newest first");
        history.Items[0].Changes.ShouldContain(c => c.Field == "Status" && c.To == "cancelled");
        history.Items.ShouldContain(e => e.Reason == "Prices refreshed to the supplier's current prices"
            && e.Changes.Any(c => c.Field == "Total" && c.From == "920.00" && c.To == "1000.00"));
        history.Items.ShouldContain(e => e.Changes.Any(c => c.Field == "Release" && c.To == ReleaseKinds.AutoBelowThreshold));
        history.Items.SelectMany(e => e.Changes).Select(c => c.Field)
            .ShouldNotContain(f => f.Contains(" by", StringComparison.Ordinal) || f == "revision", "the entry already names who acted");

        using var missing = await SendAsync(HttpMethod.Get, "/api/v1/procurement/purchase-orders/999999999/history", null, Planner);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private async Task<PurchaseOrderDetails> StepAsync(long id, string step, object? body, TestUser user, string version)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{id}/{step}", body, user, version);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PurchaseOrderDetails>(Ct))!;
    }

    private async Task<PurchaseOrderDetails> CreateAsync(CreatePurchaseOrderRequest request, TestUser? user = null)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/v1/procurement/purchase-orders", request, user ?? Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PurchaseOrderDetails>(Ct))!;
    }

    private async Task<Problem> RefusedAsync(CreatePurchaseOrderRequest request)
    {
        using var response = await SendAsync(HttpMethod.Post, "/api/v1/procurement/purchase-orders", request, Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity, await response.Content.ReadAsStringAsync(Ct));
        return await Problem.ReadAsync(response);
    }

    private async Task<PurchaseOrderDetails> SubmitAsync(long id, TestUser? user = null)
    {
        using var response = await SendAsync(HttpMethod.Post, $"/api/v1/procurement/purchase-orders/{id}/submit", null, user ?? Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PurchaseOrderDetails>(Ct))!;
    }

    private async Task<PurchaseOrderDetails> LinesAsync(long id, IReadOnlyList<PurchaseOrderLineRequest> lines)
    {
        using var response = await SendAsync(HttpMethod.Put, $"/api/v1/procurement/purchase-orders/{id}/lines", new ReplacePurchaseOrderLinesRequest(lines), Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<PurchaseOrderDetails>(Ct))!;
    }

    private async Task<T> GetAsync<T>(string path, TestUser? user = null)
    {
        using var response = await SendAsync(HttpMethod.Get, path, null, user ?? Planner);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return (await response.Content.ReadFromJsonAsync<T>(Ct))!;
    }

    /// <summary>Sends the write straight to the database in a rolled-back transaction; returns its error as the API maps it.</summary>
    private async Task<SharedKernel.Error> DatabaseErrorAsync(string sql, params (string Name, object Value)[] parameters)
    {
        await using var connection = new NpgsqlConnection(database.MigratorConnectionString);
        await connection.OpenAsync(Ct);
        await using var transaction = await connection.BeginTransactionAsync(Ct);
        await using var command = new NpgsqlCommand(sql, connection, transaction);
        foreach (var (name, value) in parameters)
        {
            command.Parameters.AddWithValue(name, value);
        }

        var exception = await Should.ThrowAsync<PostgresException>(() => command.ExecuteNonQueryAsync(Ct));
        await transaction.RollbackAsync(Ct);
        return DatabaseErrorMapper.ToError(exception).ShouldNotBeNull();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, TestUser user, string? version = null)
    {
        using var browser = _host.NewBrowser();
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative)) { Content = body is null ? null : JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _host.Token(user.Principal()));
        if (version is not null)
        {
            request.Headers.IfMatch.Add(new EntityTagHeaderValue($"\"{version}\""));
        }

        var response = await browser.Client.SendAsync(request, Ct);
        await response.Content.LoadIntoBufferAsync(Ct);
        return response;
    }
}
