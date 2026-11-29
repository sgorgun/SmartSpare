using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement;

/// <summary>Replacing the responsible employees of a supplier (PR 7k4a): what is added and removed, and only supplier roles.</summary>
public sealed class SupplierResponsibleTests
{
    private static readonly Guid Anna = Guid.Parse("00000000-0000-4000-8000-000000000012");
    private static readonly Guid Jonas = Guid.Parse("00000000-0000-4000-8000-000000000013");
    private static readonly HashSet<string> Roles = new(StringComparer.Ordinal) { "BUYER", "ACCOUNT_MANAGER" };

    [Fact]
    public void The_new_set_adds_and_removes_only_the_differences()
    {
        var current = new[] { new SupplierAssignment(Anna, "BUYER"), new SupplierAssignment(Jonas, "ACCOUNT_MANAGER") };

        var (added, removed) = SupplierResponsibleRules.Replace(current, [new(Anna, "buyer "), new(Jonas, "BUYER"), new(Jonas, "BUYER")], Roles).Value;

        added.ShouldBe([new SupplierAssignment(Jonas, "BUYER")]);
        removed.ShouldBe([new SupplierAssignment(Jonas, "ACCOUNT_MANAGER")]);
    }

    [Fact]
    public void An_empty_set_removes_everyone() =>
        SupplierResponsibleRules.Replace([new SupplierAssignment(Anna, "BUYER")], [], Roles).Value.Removed.ShouldHaveSingleItem();

    [Fact]
    public void A_role_of_another_record_kind_is_refused() =>
        SupplierResponsibleRules.Replace([], [new SupplierAssignment(Anna, "KEEPER")], Roles).Error.ShouldBe(SupplierResponsibleRules.UnknownRole);

    [Fact]
    public void A_responsible_belongs_to_its_supplier_and_records_who_assigned_it()
    {
        var responsible = new SupplierResponsible(7, Anna, "BUYER", Jonas);

        (responsible.SupplierId, responsible.EmployeeId, responsible.Role, responsible.CreatedBy).ShouldBe((7, Anna, "BUYER", (Guid?)Jonas));
    }
}
