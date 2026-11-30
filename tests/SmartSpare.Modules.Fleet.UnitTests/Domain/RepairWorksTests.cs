using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Domain.ServiceOrders;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>Repairs made of service works (STAGE_7_PLAN 4.3 item 4, PR 7m3a): scope, the order of refusals, the summed kit and the request rules.</summary>
public sealed class RepairWorksTests
{
    private const int Model = 4;
    private const short Brand = 2;

    [Theory]
    [InlineData(null, null, true)]
    [InlineData(4, null, true)]
    [InlineData(5, null, false)]
    [InlineData(null, (short)2, true)]
    [InlineData(null, (short)3, false)]
    public void A_work_applies_to_any_machine_its_brand_or_its_model(int? workModel, short? workBrand, bool applies) =>
        RepairWorks.AppliesTo(workModel, workBrand, Model, Brand).ShouldBe(applies);

    [Fact]
    public void Works_for_the_machine_pass()
    {
        ServiceWork[] works = [Work(1, Model, null), Work(2, null, Brand), Work(3, null, null)];

        RepairWorks.Check([1, 2, 3], works, Model, Brand).ShouldBeNull();
    }

    [Theory]
    [InlineData(null, null, false)]
    [InlineData(4, null, false)]
    [InlineData(5, null, false)]
    [InlineData(null, (short)2, false)]
    [InlineData(null, (short)3, false)]
    [InlineData(null, null, true)]
    public void The_picker_filter_offers_exactly_the_works_the_repair_check_accepts(int? workModel, short? workBrand, bool archived)
    {
        // STAGE_7_PLAN 14.11 (PR 7n2b): the works lookup and the server's check share one rule.
        var work = Work(1, workModel, workBrand);
        if (archived)
        {
            work.Archive(DateTimeOffset.UnixEpoch, null);
        }

        RepairWorks.Choosable(Model, Brand).Compile()(work).ShouldBe(RepairWorks.Check([1], [work], Model, Brand) is null);
    }

    [Fact]
    public void A_missing_work_is_reported_before_an_archived_or_foreign_one()
    {
        var archived = Work(1, 99, null);
        archived.Archive(DateTimeOffset.UnixEpoch, null);

        RepairWorks.Check([1, 7], [archived], Model, Brand).ShouldBe(RepairWorks.NotFound);
        RepairWorks.Check([1], [archived], Model, Brand)!.Code.ShouldBe("SS500", "archived before out of scope");
        RepairWorks.Check([1], [archived], Model, Brand)!.Description.ShouldBe("The service work W-1 is archived and cannot be chosen.");
        RepairWorks.Check([2], [Work(2, null, 3)], Model, Brand).ShouldBe(RepairWorks.NotApplicable);
    }

    [Fact]
    public void The_kit_sums_the_works_kits_per_part_in_part_order()
    {
        var oil = Work(1, null, null, new KitLine(1210, 18), new KitLine(1203, 1));
        var filters = Work(2, null, null, new KitLine(1203, 2), new KitLine(1300, 1));

        RepairWorks.Kit([oil, filters]).ShouldBe([new ServiceOrderLineDraft(1203, 3), new ServiceOrderLineDraft(1210, 18), new ServiceOrderLineDraft(1300, 1)]);
        RepairWorks.Kit([Work(3, null, null)]).ShouldBeEmpty("an inspection has no parts");
    }

    [Fact]
    public void A_repair_gives_works_or_parts_and_never_a_plan_with_them()
    {
        var validator = new CreateServiceOrderRequestValidator();

        validator.Validate(new CreateServiceOrderRequest(7, ServiceWorkIds: [1, 2])).IsValid.ShouldBeTrue();
        validator.Validate(new CreateServiceOrderRequest(7, Lines: [new CreateServiceOrderLine(1203, 1)], ServiceWorkIds: [1])).IsValid.ShouldBeTrue();
        validator.Validate(new CreateServiceOrderRequest(7, MaintenancePlanId: 3, ServiceWorkIds: [1])).IsValid.ShouldBeFalse();
        validator.Validate(new CreateServiceOrderRequest(7)).IsValid.ShouldBeFalse();
        validator.Validate(new CreateServiceOrderRequest(7, ServiceWorkIds: [1, 1])).Errors.ShouldContain(e => e.ErrorMessage.Contains("only once"));
        validator.Validate(new CreateServiceOrderRequest(7, ServiceWorkIds: [0])).IsValid.ShouldBeFalse();
        validator.Validate(new CreateServiceOrderRequest(7, ServiceWorkIds: [.. Enumerable.Range(1, 21)])).IsValid.ShouldBeFalse();
    }

    private static ServiceWork Work(int id, int? model, short? brand, params KitLine[] kit)
    {
        var work = ServiceWork.Create("W-" + id, "Work " + id, 1, model, brand, kit).Value;
        typeof(MasterRecord<int>).BaseType!.GetProperty("Id")!.SetValue(work, id);
        return work;
    }
}
