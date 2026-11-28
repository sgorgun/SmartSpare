using SmartSpare.ApiContracts.Authorization;

namespace SmartSpare.Infrastructure;

/// <summary>Permissions that need others to work, warned about on the roles screen (#232).</summary>
public sealed class PermissionDependenciesTests
{
    [Fact]
    public void Every_dependency_names_permissions_of_the_catalogue() =>
        PermissionDependencies.Needs.ShouldAllBe(n => Permissions.Exists(n.Key) && n.Value.All(Permissions.Exists));

    [Fact]
    public void The_parts_import_needs_the_part_create_and_edit_permissions()
    {
        var gap = PermissionDependencies.Gaps([Permissions.Inventory.Import.Run, Permissions.Inventory.Part.Edit]).ShouldHaveSingleItem();

        gap.Permission.ShouldBe(Permissions.Inventory.Import.Run);
        gap.Missing.ShouldBe([Permissions.Inventory.Part.Create]);
    }

    [Fact]
    public void A_role_with_everything_it_needs_or_without_the_import_has_no_gap()
    {
        PermissionDependencies.Gaps([Permissions.Inventory.Import.Run, Permissions.Inventory.Part.Create, Permissions.Inventory.Part.Edit]).ShouldBeEmpty();
        PermissionDependencies.Gaps([Permissions.Inventory.Part.View]).ShouldBeEmpty();
    }

    [Fact]
    public void Every_default_role_holds_what_its_permissions_need() =>
        DefaultRoles.Bundles.ShouldAllBe(b => PermissionDependencies.Gaps(b.Value).Count == 0);
}
