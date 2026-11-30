using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Features.ApprovalThresholds;
using SmartSpare.Modules.Procurement.Features.PurchaseOrders;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The steps after submit as pure decisions (STAGE_7_PLAN 5.1 and 14.12, PR 7o2): four-eyes for everyone, the brand scope
/// over every line (#53), If-Match, return to draft, export, cancel and the allowed actions; plus the rules extracted in
/// 7o2 (14.13): the list query, the summary, the threshold set and remove, and the references of a new order.
/// </summary>
public sealed class OrderDecisionsTests
{
    private static readonly Guid Author = Guid.Parse("00000000-0000-4000-8000-000000000002");
    private static readonly Guid Other = Guid.Parse("00000000-0000-4000-8000-000000000003");
    private const short Jd = 3;
    private const short Claas = 5;

    private static readonly ActorFacts JdManager = new(Other, Set(OrderDecisions.ApprovePermission, OrderDecisions.CancelPermission, OrderDecisions.CreatePermission), new HashSet<short> { Jd });
    private static readonly ActorFacts Sponsor = new(Other, Set(OrderDecisions.ApprovePermission, OrderDecisions.ApproveAnyBrandPermission), new HashSet<short>());

    [Fact]
    public void The_domain_names_the_permissions_of_the_catalogue()
    {
        OrderDecisions.CreatePermission.ShouldBe(Permissions.Procurement.PurchaseOrder.Create);
        OrderDecisions.ApprovePermission.ShouldBe(Permissions.Procurement.PurchaseOrder.Approve);
        OrderDecisions.ApproveAnyBrandPermission.ShouldBe(Permissions.Procurement.PurchaseOrder.ApproveAnyBrand);
        OrderDecisions.CancelPermission.ShouldBe(Permissions.Procurement.PurchaseOrder.Cancel);
        OrderDecisions.CancelAnyBrandPermission.ShouldBe(Permissions.Procurement.PurchaseOrder.CancelAnyBrand);
        new[] { OrderActions.EditLines, OrderActions.RefreshPrices, OrderActions.Submit, OrderActions.Approve, OrderActions.ReturnToDraft, OrderActions.Export, OrderActions.Cancel }
            .ShouldBe([PurchaseOrderActions.EditLines, PurchaseOrderActions.RefreshPrices, PurchaseOrderActions.Submit, PurchaseOrderActions.Approve,
                PurchaseOrderActions.ReturnToDraft, PurchaseOrderActions.Export, PurchaseOrderActions.Cancel]);
    }

    [Fact]
    public void The_author_never_approves_the_own_order_not_even_with_every_permission()
    {
        var superadministrator = new ActorFacts(Author, Set(OrderDecisions.ApprovePermission, OrderDecisions.ApproveAnyBrandPermission), new HashSet<short> { Jd, Claas });

        var refused = OrderDecisions.CheckApprove(Pending(Jd), superadministrator, "PO-2026-000412")!;

        refused.Code.ShouldBe("SS301");
        refused.Description.ShouldBe("Four-eyes rule: purchase order PO-2026-000412 must be approved by someone other than its author.");
    }

    [Fact]
    public void A_brand_manager_approves_only_when_every_line_is_of_their_brands()
    {
        OrderDecisions.CheckApprove(Pending(Jd), JdManager, "PO-1").ShouldBeNull();
        OrderDecisions.CheckApprove(Pending(Jd, Claas), JdManager, "PO-1").ShouldBe(OrderDecisions.OutOfBrandScope);
        OrderDecisions.CheckApprove(Pending(Jd, Claas), Sponsor, "PO-1").ShouldBeNull("any brand passes every order");
        OrderDecisions.CheckApprove(Pending(), JdManager, "PO-1").ShouldBe(OrderDecisions.OutOfBrandScope, "an order without lines has no brand in scope");
    }

    [Fact]
    public void Only_an_order_that_requires_approval_waits_for_it()
    {
        var released = Pending(Jd) with { Status = PoStatus.Approved };
        OrderDecisions.CheckApprove(released, Sponsor, "PO-1")!.Description.ShouldBe("Purchase order PO-1 is approved, expected pending approval");

        var notRequired = Pending(Jd) with { ApprovalRequired = false };
        OrderDecisions.CheckApprove(notRequired, Sponsor, "PO-1")!.Code.ShouldBe("SS300");
        OrderDecisions.CheckApprove(Pending(Jd), JdManager with { Permissions = Set() }, "PO-1").ShouldBe(OrderDecisions.NotAllowed);
    }

    [Fact]
    public void If_match_is_required_and_must_be_the_current_version()
    {
        OrderDecisions.CheckVersion(null, 7).ShouldBe(OrderDecisions.VersionRequired);
        OrderDecisions.CheckVersion(6, 7).ShouldBe(OrderDecisions.ChangedMeanwhile, "the second of two concurrent approvals gets 409 (14.12 item 6)");
        OrderDecisions.CheckVersion(7, 7).ShouldBeNull();
    }

    [Theory]
    [InlineData("PendingApproval", true)]
    [InlineData("Approved", true)]
    [InlineData("Draft", false)]
    [InlineData("Exported", false)]
    [InlineData("Cancelled", false)]
    public void An_order_returns_to_draft_from_pending_or_released_before_export(string status, bool allowed)
    {
        var refused = OrderDecisions.CheckReturnToDraft(Pending(Jd) with { Status = Enum.Parse<PoStatus>(status) }, JdManager);

        if (allowed)
        {
            refused.ShouldBeNull();
            return;
        }

        refused!.Code.ShouldBe("SS300");
        refused.Description.ShouldEndWith("cannot be returned to draft.");
    }

    [Fact]
    public void An_order_with_received_goods_never_returns_to_draft_whatever_its_status()
    {
        var refused = OrderDecisions.CheckReturnToDraft(Pending(Jd) with { Status = PoStatus.Approved, HasReceipts = true }, JdManager);

        refused.ShouldBe(OrderDecisions.HasReceipts);
        refused!.Description.ShouldBe("A purchase order with received goods cannot be returned to draft.");
    }

    [Fact]
    public void Returning_to_draft_needs_an_approver_within_scope()
    {
        OrderDecisions.CheckReturnToDraft(Pending(Claas), JdManager).ShouldBe(OrderDecisions.OutOfBrandScope);
        OrderDecisions.CheckReturnToDraft(Pending(Jd), JdManager with { Permissions = Set(OrderDecisions.CreatePermission) }).ShouldBe(OrderDecisions.NotAllowed);
    }

    [Fact]
    public void Cancelling_is_brand_scoped_and_refused_after_a_receipt_or_once_closed()
    {
        OrderDecisions.CheckCancel(Pending(Jd), JdManager).ShouldBeNull();
        OrderDecisions.CheckCancel(Pending(Claas), JdManager).ShouldBe(OrderDecisions.OutOfBrandScope);
        OrderDecisions.CheckCancel(Pending(Jd) with { Status = PoStatus.PartiallyReceived, HasReceipts = true }, JdManager)
            .ShouldBeNull("14.14: cancelling closes the remaining quantities; what was received stays");
        OrderDecisions.CheckCancel(Pending(Jd) with { Status = PoStatus.Received }, JdManager)!.Description.ShouldBe("A purchase order that is received cannot be cancelled.");
        OrderDecisions.CheckCancel(Pending(Jd), Sponsor).ShouldBe(OrderDecisions.NotAllowed, "a sponsor approves but does not cancel");
    }

    [Fact]
    public void Only_a_released_order_is_exported_by_a_buyer()
    {
        OrderDecisions.CheckExport(Pending(Jd) with { Status = PoStatus.Approved }, JdManager).ShouldBeNull();
        OrderDecisions.CheckExport(Pending(Jd), JdManager)!.Description.ShouldBe("A purchase order that is pending approval cannot be exported; only a released one can.");
        OrderDecisions.CheckExport(Pending(Jd) with { Status = PoStatus.Approved }, Sponsor).ShouldBe(OrderDecisions.NotAllowed);
    }

    [Fact]
    public void The_allowed_actions_are_exactly_the_steps_the_user_may_take_now()
    {
        var draft = Pending(Jd) with { Status = PoStatus.Draft, ApprovalRequired = null, CreatedBy = Other };
        OrderDecisions.Allowed(draft, JdManager, "PO-1").ShouldBe([OrderActions.EditLines, OrderActions.RefreshPrices, OrderActions.Submit, OrderActions.Cancel]);

        OrderDecisions.Allowed(Pending(Jd), JdManager, "PO-1").ShouldBe([OrderActions.Approve, OrderActions.ReturnToDraft, OrderActions.Cancel]);
        OrderDecisions.Allowed(Pending(Jd) with { CreatedBy = Other }, JdManager, "PO-1")
            .ShouldNotContain(OrderActions.Approve, "the author never sees Approve");

        var released = Pending(Jd) with { Status = PoStatus.Approved };
        OrderDecisions.Allowed(released, JdManager, "PO-1").ShouldBe([OrderActions.ReturnToDraft, OrderActions.Export, OrderActions.Cancel]);
        OrderDecisions.Allowed(released with { Status = PoStatus.Received }, JdManager, "PO-1").ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("  ", false)]
    [InlineData(" Supplier price changes next week ", true)]
    public void A_step_with_a_reason_needs_one(string? reason, bool valid)
    {
        var result = OrderDecisions.Reason(reason);

        result.IsSuccess.ShouldBe(valid);
        if (valid)
        {
            result.Value.ShouldBe("Supplier price changes next week");
        }

        OrderDecisions.Reason(new string('x', 301)).Error.ShouldBe(OrderDecisions.ReasonRequired);
    }

    [Fact]
    public void A_changed_price_is_shown_with_both_prices_only_in_the_orders_currency()
    {
        var current = new Dictionary<long, PriceFacts> { [1] = new(50.00m, "EUR"), [2] = new(3.10m, "EUR"), [3] = new(9.00m, "USD") };

        var changes = LinePriceChanges.Find([(1, 46.00m), (2, 3.10m), (3, 8.00m), (4, 1.00m)], current, "EUR");

        changes.ShouldBe([new PriceChange(1, 46.00m, 50.00m)]);
    }

    [Fact]
    public void Refreshing_prices_re_prices_only_a_draft_and_only_the_changed_lines()
    {
        var order = PurchaseOrder.Draft(7, 1, "EUR", false, null, Author).Value;
        order.ReplaceLines([new PurchaseOrderLineDraft(1, 20, 46.00m), new PurchaseOrderLineDraft(2, 3, 3.10m)]);

        var changed = order.RefreshPrices(new Dictionary<long, decimal> { [1] = 50.00m, [2] = 3.10m }).Value;

        changed.ShouldHaveSingleItem().PartId.ShouldBe(1);
        order.PriceOf(1).ShouldBe(50.00m);
        order.PriceOf(2).ShouldBe(3.10m);
    }

    [Fact]
    public void A_step_checks_the_version_first_then_the_reason_then_its_own_rule()
    {
        OrderDecisions.Step(OrderActions.Cancel, Pending(Claas), JdManager, "PO-1", 6, 7, null).Error
            .ShouldBe(OrderDecisions.ChangedMeanwhile, "a stale version wins over every other refusal");
        OrderDecisions.Step(OrderActions.Cancel, Pending(Claas), JdManager, "PO-1", 7, 7, " ").Error
            .ShouldBe(OrderDecisions.ReasonRequired, "the reason is checked before the brand scope");
        OrderDecisions.Step(OrderActions.Cancel, Pending(Claas), JdManager, "PO-1", 7, 7, "Not needed").Error.ShouldBe(OrderDecisions.OutOfBrandScope);
        OrderDecisions.Step(OrderActions.Cancel, Pending(Jd), JdManager, "PO-1", 7, 7, " Not needed ").Value.ShouldBe("Not needed");
    }

    [Fact]
    public void Approve_and_export_take_no_reason_and_dispatch_to_their_own_check()
    {
        OrderDecisions.Step(OrderActions.Approve, Pending(Jd), JdManager, "PO-1", 7, 7, null).Value.ShouldBeEmpty();
        OrderDecisions.Step(OrderActions.Approve, Pending(Jd) with { CreatedBy = Other }, JdManager, "PO-1", 7, 7, null).Error.Code.ShouldBe("SS301");
        OrderDecisions.Step(OrderActions.Export, Pending(Jd), JdManager, "PO-1", 7, 7, null).Error.Code.ShouldBe("SS300");
        OrderDecisions.Step(OrderActions.ReturnToDraft, Pending(Jd), JdManager, "PO-1", 7, 7, "Add a line").Value.ShouldBe("Add a line");
        Should.Throw<ArgumentOutOfRangeException>(() => OrderDecisions.Step(OrderActions.Submit, Pending(Jd), JdManager, "PO-1", 7, 7, null));
    }

    [Fact]
    public void The_brands_of_an_order_count_a_part_without_a_copied_brand_as_no_ones()
    {
        var brands = OrderBrands.Of([10, 11, 12], new Dictionary<long, short> { [10] = Jd, [11] = Jd });

        brands.ShouldBe(new HashSet<short> { Jd, OrderBrands.NoBrand }, ignoreOrder: true);
        OrderDecisions.InBrandScope(JdManager, OrderDecisions.ApproveAnyBrandPermission, brands)
            .ShouldBeFalse("a part whose brand is not copied yet is in no one's scope, as in the database");
    }

    [Fact]
    public void A_refresh_applies_only_prices_in_the_orders_currency()
    {
        var current = new Dictionary<long, PriceFacts> { [1] = new(50.00m, "EUR"), [2] = new(9.00m, "USD") };

        LinePriceChanges.InCurrency(current, "EUR").ShouldBe(new Dictionary<long, decimal> { [1] = 50.00m });
    }

    [Fact]
    public void The_command_validators_apply_the_shared_request_rules()
    {
        new CreatePurchaseOrderCommandValidator().Validate(new CreatePurchaseOrderCommand(new CreatePurchaseOrderRequest(7, 1, true, null, [])))
            .Errors.ShouldContain(e => e.ErrorMessage == "An urgent order needs a reason (US16).");
        new ReplacePurchaseOrderLinesCommandValidator().Validate(new ReplacePurchaseOrderLinesCommand(1, new ReplacePurchaseOrderLinesRequest([new(5, 1), new(5, 2)])))
            .Errors.ShouldContain(e => e.ErrorMessage == "Each part appears only once.");
        new SetApprovalThresholdCommandValidator().Validate(new SetApprovalThresholdCommand("EUR", new ApprovalThresholdWrite(0), null)).IsValid.ShouldBeFalse();
        new SetApprovalThresholdCommandValidator().Validate(new SetApprovalThresholdCommand("EUR", new ApprovalThresholdWrite(5000.00m), 3)).IsValid.ShouldBeTrue();
        new PurchaseOrderStepCommandValidator().Validate(new PurchaseOrderStepCommand(1, OrderActions.Cancel, new string('x', 301), 7)).IsValid.ShouldBeFalse();
        new PurchaseOrderStepCommandValidator().Validate(new PurchaseOrderStepCommand(1, OrderActions.Approve, null, 7)).IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData("Draft", "Approved", "Released")]
    [InlineData("PendingApproval", "Approved", "Released")]
    [InlineData("Approved", "Draft", "ReturnedToDraft")]
    [InlineData("PendingApproval", "Draft", "None")]
    [InlineData("Approved", "Cancelled", "Cancelled")]
    [InlineData("Exported", "Cancelled", "Cancelled")]
    [InlineData("PartiallyReceived", "Cancelled", "Cancelled")]
    [InlineData("Draft", "Cancelled", "None")]
    [InlineData("PendingApproval", "Cancelled", "None")]
    [InlineData("Draft", "PendingApproval", "None")]
    [InlineData("Approved", "Exported", "None")]
    public void Only_changes_that_start_or_end_expected_receipts_write_an_event(string before, string after, string kind) =>
        PurchaseOrderEvents.Kind(Enum.Parse<PoStatus>(before), Enum.Parse<PoStatus>(after)).ShouldBe(Enum.Parse<OrderEventKind>(kind));

    [Fact]
    public void A_release_carries_the_open_quantity_of_every_line_and_the_revision()
    {
        var order = PurchaseOrder.Draft(7, 3, "EUR", false, null, Author).Value;
        order.ReplaceLines([new PurchaseOrderLineDraft(9, 20, 46.00m), new PurchaseOrderLineDraft(4, 3, 3.10m)]);
        var at = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);

        var released = PurchaseOrderEvents.Released(order, Other, at);

        released.WarehouseId.ShouldBe((short)3);
        released.Lines.Select(l => (l.PartId, l.OpenQuantity)).ShouldBe([(4L, 3m), (9L, 20m)], "in part order");
        released.Revision.ShouldBe(order.Revision);
        released.ActorId.ShouldBe(Other);
        released.OccurredAt.ShouldBe(at, "the time comes from the clock, not DateTimeOffset.UtcNow");
        PurchaseOrderEvents.After(PoStatus.Approved, order, Other, at).ShouldBeOfType<PurchaseOrderReturnedToDraft>().Revision.ShouldBe(order.Revision);
    }

    // --- Rules extracted in 7o2 (14.13) ---

    [Theory]
    [InlineData(null, 1, 20, null)]
    [InlineData("pendingApproval", 1, 20, "PendingApproval")]
    public void The_list_query_parses_a_known_status(string? status, int page, int pageSize, string? expected) =>
        PurchaseOrderListFilter.Parse(status, page, pageSize).Value.ShouldBe(expected is null ? null : Enum.Parse<PoStatus>(expected));

    [Fact]
    public void The_list_query_refuses_bad_paging_and_an_unknown_status()
    {
        PurchaseOrderListFilter.Parse(null, 0, 20).Error.ShouldBe(CatalogErrors.InvalidPaging);
        PurchaseOrderListFilter.Parse(null, 1, 101).Error.ShouldBe(CatalogErrors.InvalidPaging);
        PurchaseOrderListFilter.Parse("pending_approval", 1, 20).Error.ShouldBe(PurchaseOrderStatusNames.InvalidStatus);
    }

    [Fact]
    public void A_summary_spells_the_status_and_words_the_release()
    {
        var order = PurchaseOrder.Draft(7, 1, "EUR", true, "Harvest breakdown", Author).Value;

        var summary = PurchaseOrderSummaries.Of(order, "JD-PD", "John Deere Parts", "VLN", 9120);

        summary.Status.ShouldBe(PurchaseOrderStatuses.Draft);
        summary.SupplierCode.ShouldBe("JD-PD");
        summary.WarehouseCode.ShouldBe("VLN");
        summary.IsUrgent.ShouldBeTrue();
        summary.ReleaseNote.ShouldBeNull("not released yet");
        summary.Version.ShouldBe("9120");
    }

    [Fact]
    public void A_threshold_change_needs_the_version_but_a_new_currency_does_not()
    {
        ApprovalThreshold.CheckSet(exists: false, version: null).ShouldBeNull();
        ApprovalThreshold.CheckSet(exists: true, version: null).ShouldBe(CatalogErrors.VersionRequired);
        ApprovalThreshold.CheckSet(exists: true, version: 3).ShouldBeNull();
        ApprovalThreshold.CheckRemove(exists: false, version: 3).ShouldBe(ApprovalThreshold.NotFound);
        ApprovalThreshold.CheckRemove(exists: true, version: null).ShouldBe(CatalogErrors.VersionRequired);
        ApprovalThreshold.CheckRemove(exists: true, version: 3).ShouldBeNull();
    }

    [Fact]
    public void A_new_order_needs_a_known_active_supplier_and_a_hub_that_is_not_archived()
    {
        var supplier = new SupplierFacts("JD-PD", false, "EUR");

        NewOrderReferences.Check(supplier, null).Value.ShouldBe("EUR", "a hub missing from the copy passes: Inventory is the source of truth (14.10)");
        NewOrderReferences.Check(supplier, new ChosenReference("warehouse", "VLN", false)).Value.ShouldBe("EUR");
        NewOrderReferences.Check(null, null).Error.ShouldBe(OrderErrors.UnknownSupplier);
        NewOrderReferences.Check(supplier with { IsArchived = true }, null).Error.Description.ShouldBe("The supplier JD-PD is archived and cannot be chosen.");
        NewOrderReferences.Check(supplier, new ChosenReference("warehouse", "ARC", true)).Error.Description.ShouldBe("The warehouse ARC is archived and cannot be chosen.");
    }

    [Fact]
    public void The_author_is_told_why_approve_is_missing_in_the_words_of_the_refusal()
    {
        var authorApprover = new ActorFacts(Author, Set(OrderDecisions.ApprovePermission, OrderDecisions.ApproveAnyBrandPermission), new HashSet<short> { Jd });
        var authorPlanner = new ActorFacts(Author, Set(OrderDecisions.CreatePermission), new HashSet<short>());

        var reason = OrderDecisions.ApproveBlockedBy(Pending(Jd), authorApprover, "PO-2026-000412");

        reason.ShouldBe(OrderDecisions.CheckApprove(Pending(Jd), authorApprover, "PO-2026-000412")!.Description);
        reason.ShouldBe("Four-eyes rule: purchase order PO-2026-000412 must be approved by someone other than its author.");
        OrderDecisions.ApproveBlockedBy(Pending(Jd), authorPlanner, "PO-2026-000412").ShouldBe(reason, "no right lets an author approve");
        OrderDecisions.Allowed(Pending(Jd), authorApprover, "PO-2026-000412").ShouldNotContain(OrderActions.Approve);
    }

    [Fact]
    public void An_approver_outside_the_brands_of_the_lines_is_told_so()
    {
        OrderDecisions.ApproveBlockedBy(Pending(Jd, Claas), JdManager, "PO-1").ShouldBe(OrderDecisions.OutOfBrandScope.Description);
        OrderDecisions.ApproveBlockedBy(Pending(Jd, Claas), Sponsor, "PO-1").ShouldBeNull("any brand passes every order");
        OrderDecisions.ApproveBlockedBy(Pending(Jd), JdManager, "PO-1").ShouldBeNull("the approver may approve, so nothing blocks it");
    }

    [Fact]
    public void Nothing_blocks_approve_on_an_order_that_does_not_wait_for_it_or_for_a_non_approver()
    {
        var viewer = new ActorFacts(Other, Set(), new HashSet<short> { Jd });

        OrderDecisions.ApproveBlockedBy(Pending(Jd, Claas), viewer, "PO-1").ShouldBeNull("not an approver: no sentence to explain");
        OrderDecisions.ApproveBlockedBy(Pending(Jd) with { Status = PoStatus.Draft }, JdManager with { UserId = Author }, "PO-1").ShouldBeNull();
        OrderDecisions.ApproveBlockedBy(Pending(Jd) with { Status = PoStatus.Approved, ApprovalRequired = false }, JdManager with { UserId = Author }, "PO-1")
            .ShouldBeNull("a release below the threshold is not an approval");
    }

    private static OrderFacts Pending(params short[] brands) =>
        new(PoStatus.PendingApproval, true, Author, false, brands.ToHashSet());

    private static HashSet<string> Set(params string[] permissions) => [.. permissions];
}
