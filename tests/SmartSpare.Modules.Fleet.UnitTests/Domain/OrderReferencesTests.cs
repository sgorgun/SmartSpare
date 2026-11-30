using SmartSpare.Modules.Fleet.Domain.ServiceOrders;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>
/// The active-entry rule of service orders (STAGE_7_PLAN 4.1, 14.10, PR 7n1b): unknown parts, inactive parts, a
/// decommissioned machine and an archived customer, in the words the database raises too.
/// </summary>
public sealed class OrderReferencesTests
{
    private static readonly Dictionary<long, ChosenReference> Copy = new()
    {
        [1203] = new("part", "RE504836", false),
        [1210] = new("part", "AL38025", true),
        [1301] = new("part", "DZ101880", true),
    };

    [Fact]
    public void Active_parts_of_the_copy_pass() => OrderReferences.CheckParts([1203], Copy).ShouldBeNull();

    [Fact]
    public void A_part_missing_from_the_copy_is_unknown_before_any_inactive_one() =>
        OrderReferences.CheckParts([1210, 9999], Copy).ShouldBe(FleetErrors.UnknownPart);

    [Fact]
    public void The_first_inactive_part_in_request_order_is_named()
    {
        var error = OrderReferences.CheckParts([1203, 1301, 1210], Copy)!;

        error.Code.ShouldBe("SS500");
        error.Description.ShouldBe("The part DZ101880 is archived and cannot be chosen.");
    }

    [Fact]
    public void A_decommissioned_machine_is_refused_before_its_customer() =>
        OrderReferences.CheckMachine(machineInService: false, new("customer", "CUST-000142", true)).ShouldBe(FleetErrors.MachineNotActive);

    [Fact]
    public void An_archived_customer_is_named_by_code()
    {
        var error = OrderReferences.CheckMachine(machineInService: true, new("customer", "CUST-000142", true))!;

        error.Code.ShouldBe("SS500");
        error.Description.ShouldBe("The customer CUST-000142 is archived and cannot be chosen.");
    }

    [Fact]
    public void An_active_customer_passes() =>
        OrderReferences.CheckMachine(machineInService: true, new("customer", "CUST-000142", false)).ShouldBeNull();
}
