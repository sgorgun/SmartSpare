using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Modules.Identity.Domain;
using SmartSpare.Modules.Identity.Domain.Organisation;

namespace SmartSpare.Modules.Identity;

/// <summary>
/// The rights rules of positions and roles as pure decisions (ADR 0028, PR 7k4b): each rule, and the order in which the
/// API answers when a change breaks several.
/// </summary>
public sealed class OrganisationPolicyTests
{
    private static readonly (string, string) Conflict = (Permissions.Procurement.PurchaseOrder.Create, Permissions.Procurement.Supplier.Edit);

    private static readonly PositionChangeFacts Allowed = new(
        IsLocked: false, IsOwnPosition: false, DutyConflict: null, WasAdministrator: false, StaysAdministrator: false, AnotherAdministratorExists: false);

    [Fact]
    public void An_ordinary_position_change_is_allowed() =>
        OrganisationPolicy.PositionChange(Allowed).ShouldBeNull();

    [Fact]
    public void A_locked_position_is_refused_before_anything_else() =>
        OrganisationPolicy.PositionChange(Allowed with { IsLocked = true, IsOwnPosition = true, DutyConflict = Conflict }).ShouldBe(RoleErrors.PositionLocked);

    [Fact]
    public void Nobody_changes_their_own_position_even_without_a_conflict() =>
        OrganisationPolicy.PositionChange(Allowed with { IsOwnPosition = true, DutyConflict = Conflict }).ShouldBe(RoleErrors.OwnPosition);

    [Fact]
    public void A_template_with_conflicting_duties_is_refused_and_names_the_pair()
    {
        var refusal = OrganisationPolicy.PositionChange(Allowed with { DutyConflict = Conflict, WasAdministrator = true }).ShouldNotBeNull();

        refusal.ShouldBe(RoleErrors.DutyConflict(Conflict));
        refusal.Description.ShouldContain(Permissions.Procurement.Supplier.Edit);
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, true, false)]
    [InlineData(true, true, false, false)]
    [InlineData(false, false, false, false)]
    public void The_last_administrator_is_never_taken_away(bool was, bool stays, bool another, bool refused)
    {
        OrganisationPolicy.LosesLastAdministrator(was, stays, another).ShouldBe(refused);
        var refusal = OrganisationPolicy.PositionChange(Allowed with { WasAdministrator = was, StaysAdministrator = stays, AnotherAdministratorExists = another });
        (refusal == OrganisationErrors.LastAdministrator).ShouldBe(refused);
    }

    [Theory]
    [InlineData(true, true, "Identity.PositionLocked")]
    [InlineData(false, true, "SS501")]
    [InlineData(false, false, null)]
    public void A_position_is_archived_only_unlocked_and_unheld(bool locked, bool held, string? code) =>
        OrganisationPolicy.PositionArchive(locked, held)?.Code.ShouldBe(code);

    [Fact]
    public void A_role_change_refuses_locked_then_own_then_conflicting()
    {
        OrganisationPolicy.RoleChange(isLocked: true, heldByUser: true, Conflict).ShouldBe(RoleErrors.Locked);
        OrganisationPolicy.RoleChange(isLocked: false, heldByUser: true, Conflict).ShouldBe(RoleErrors.OwnRole);
        OrganisationPolicy.RoleChange(isLocked: false, heldByUser: false, Conflict).ShouldBe(RoleErrors.DutyConflict(Conflict));
        OrganisationPolicy.RoleChange(isLocked: false, heldByUser: false, null).ShouldBeNull();
    }

    [Fact]
    public void A_role_in_a_template_is_not_archived_and_the_superadministrator_role_is_not_copied()
    {
        OrganisationPolicy.RoleArchive(heldByPosition: true).ShouldBe(RoleErrors.InUse);
        OrganisationPolicy.RoleArchive(heldByPosition: false).ShouldBeNull();
        OrganisationPolicy.RoleCopy(AppRoles.Superadministrator).ShouldBe(RoleErrors.SuperadministratorRole);
        OrganisationPolicy.RoleCopy(AppRoles.InventoryPlanner).ShouldBeNull();
    }
}
