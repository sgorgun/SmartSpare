using SmartSpare.Modules.Forecasting.Domain.Recommendations;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The recommendation engine (STAGE_8_PLAN 5.3, US10, US13, UC01) on hand-made positions: the UC01 example, no donor, a donor
/// below its own requirement, a route over 24 hours, two donors, MOQ and pack rounding, no supplier, the planner's maximum, and
/// the NFR08 identity every proposal must satisfy (the database's <c>ck_recommendation_net_position</c>).
/// </summary>
public sealed class RecommendationEngineTests
{
    private const short Klp = 1;
    private const short Pnv = 2;
    private const short Vno = 3;
    private const long Part = 4821;

    // UC01: CP-4821 at PNV needs 22 (a 3.4, b 8, c 6.8, d 3.8) with 6 available and 5 in transit: net -11.
    private static readonly HubPosition PnvShort = new(Pnv, Part, 6, 5, new Drivers(3.4m, 8m, 6.8m, 3.8m));
    private static readonly HubPosition KlpRich = new(Klp, Part, 38, 0, new Drivers(2m, 2m, 4m, 2m));
    private static readonly TransferRoute KlpToPnv = new(Klp, Pnv, 6, 45);
    private static readonly SupplierTerms Supplier = new(7, 10, 5, 18.5m);

    private static Dictionary<long, SupplierTerms> Suppliers(SupplierTerms? terms = null) => new() { [Part] = terms ?? Supplier };

    [Fact]
    public void The_uc01_example_moves_the_shortage_from_the_donor_with_surplus_and_saves_the_purchase()
    {
        var proposal = RecommendationEngine.Propose([PnvShort, KlpRich], [KlpToPnv], Suppliers()).ShouldHaveSingleItem();

        (proposal.Kind, proposal.DonorWarehouseId, proposal.ShortageQty, proposal.Quantity).ShouldBe((ProposalKind.Transfer, (short?)Klp, 11m, 11m));
        proposal.Position.Net.ShouldBe(-11m);
        proposal.EstimatedCostEur.ShouldBe(45m, "the route's transport cost");
        proposal.AlternativeCostEur.ShouldBe(15 * 18.5m, "the purchase it saves: 11 rounded up to the MOQ of 10 and whole packs of 5 = 15");
    }

    [Fact]
    public void Without_a_donor_the_shortage_is_bought_from_the_primary_supplier_at_least_the_moq_in_whole_packs()
    {
        var proposal = RecommendationEngine.Propose([PnvShort], [], Suppliers()).ShouldHaveSingleItem();

        (proposal.Kind, proposal.Supplier!.SupplierId, proposal.Quantity, proposal.NoSupplier).ShouldBe((ProposalKind.Purchase, 7, 15m, false));
        proposal.EstimatedCostEur.ShouldBe(15 * 18.5m);
        RecommendationEngine.PurchaseQuantity(new SupplierTerms(7, 20, null, null), 3).ShouldBe(20, "the MOQ");
        RecommendationEngine.PurchaseQuantity(new SupplierTerms(7, null, 6, null), 7).ShouldBe(12, "two packs of 6");
        RecommendationEngine.PurchaseQuantity(null, 7).ShouldBe(7);
    }

    [Fact]
    public void A_donor_below_its_own_requirement_or_beyond_24_hours_gives_nothing()
    {
        var poorDonor = KlpRich with { Available = 10 };   // exactly its requirement of 10: no surplus, no shortage
        var farDonor = new HubPosition(Vno, Part, 50, 0, Drivers.None);

        var proposals = RecommendationEngine.Propose([PnvShort, poorDonor, farDonor], [KlpToPnv, new TransferRoute(Vno, Pnv, 30, 20)], Suppliers());

        proposals.ShouldHaveSingleItem().Kind.ShouldBe(ProposalKind.Purchase);
    }

    [Fact]
    public void The_cheapest_donor_that_covers_all_gives_otherwise_the_largest_gives_what_it_can_and_the_rest_comes_from_the_next()
    {
        var cheapSmall = new HubPosition(Klp, Part, 14, 0, new Drivers(0, 0, 0, 10m));   // surplus 4
        var dearLarge = new HubPosition(Vno, Part, 20, 0, Drivers.None);                  // surplus 20
        var routes = new[] { KlpToPnv, new TransferRoute(Vno, Pnv, 12, 90) };

        var single = RecommendationEngine.Propose([PnvShort, cheapSmall, dearLarge], routes, Suppliers()).ShouldHaveSingleItem();
        (single.DonorWarehouseId, single.Quantity).ShouldBe(((short?)Vno, 11m), "only VNO covers all 11");

        var bothSmall = RecommendationEngine.Propose([PnvShort, cheapSmall, dearLarge with { Available = 8 }], routes, Suppliers());
        bothSmall.Select(p => (p.Kind, p.DonorWarehouseId, p.Quantity)).ShouldBe(
        [
            (ProposalKind.Transfer, (short?)Vno, 8m),
            (ProposalKind.Transfer, (short?)Klp, 3m),
        ], "the largest first, then the next for the rest");
    }

    [Fact]
    public void A_part_without_a_primary_supplier_is_flagged_and_kept()
    {
        var proposal = RecommendationEngine.Propose([PnvShort], [], new Dictionary<long, SupplierTerms>()).ShouldHaveSingleItem();

        (proposal.Kind, proposal.NoSupplier, proposal.Supplier, proposal.Quantity, proposal.EstimatedCostEur)
            .ShouldBe((ProposalKind.Purchase, true, (SupplierTerms?)null, 11m, (decimal?)null));
    }

    [Fact]
    public void A_planner_s_maximum_caps_what_the_hub_is_sent_and_a_full_hub_gets_nothing()
    {
        var capped = RecommendationEngine.Propose([PnvShort with { MaxStock = 15 }], [], Suppliers(new SupplierTerms(7, null, null, 1))).ShouldHaveSingleItem();
        capped.Quantity.ShouldBe(4m, "6 available + 5 in transit + 4 = the maximum of 15");

        RecommendationEngine.Propose([PnvShort with { MaxStock = 11 }], [], Suppliers()).ShouldBeEmpty();
    }

    [Fact]
    public void Every_proposal_satisfies_the_nfr08_identity_and_a_hub_without_a_shortage_gets_nothing()
    {
        var fine = new HubPosition(Vno, Part, 30, 0, Drivers.Of(3.33333, 1.11111, 2.22222, 4.44444));
        var proposals = RecommendationEngine.Propose([PnvShort, KlpRich with { Available = 12 }, fine], [KlpToPnv], Suppliers());

        proposals.ShouldNotBeEmpty();
        proposals.ShouldAllBe(p => p.Position.Net == p.Position.Available + p.Position.InTransit
            - (p.Position.Drivers.BaseDemand + p.Position.Drivers.Maintenance + p.Position.Drivers.LeadTimeBuffer + p.Position.Drivers.SafetyStock));
        proposals.ShouldNotContain(p => p.Position.WarehouseId == Vno);
        fine.Drivers.ShouldBe(new Drivers(3.333m, 1.111m, 2.222m, 4.444m), "rounded to the stored three decimals");
        proposals.Sum(p => p.Quantity).ShouldBeGreaterThanOrEqualTo(11m, "the shortage is covered");
    }

    [Fact]
    public void Positions_cover_every_hub_of_a_planned_part_and_leave_out_parts_nobody_plans_for()
    {
        var needs = new Drivers(1, 2, 3, 4);
        var positions = RecommendationEngine.Positions(
            new Dictionary<(short WarehouseId, long PartId), Drivers> { [(Pnv, Part)] = needs, [(Vno, Part)] = needs },
            new Dictionary<(short WarehouseId, long PartId), HubStock>
            {
                [(Vno, Part)] = new(-1, 2, 40),
                [(Klp, Part)] = new(38, 0),
                [(Klp, Part + 1)] = new(99, 0),
            });

        positions.ShouldBe(
        [
            new HubPosition(Klp, Part, 38, 0, Drivers.None),       // stock and no plan: no requirement, so all of it is surplus
            new HubPosition(Pnv, Part, 0, 0, needs),               // a plan and no stock row: nothing available
            new HubPosition(Vno, Part, 0, 2, needs, 40),           // never below zero
        ]);
    }
}
