using SmartSpare.Modules.Identity.Domain;
using SmartSpare.Modules.Identity.Domain.Organisation;

namespace SmartSpare.Modules.Identity;

/// <summary>
/// The rights rules of employees and accounts as pure decisions (ADR 0028, Identity policy part 2, STAGE_7_PLAN 12.3):
/// each rule, and the order in which the API answers when a change breaks several.
/// </summary>
public sealed class EmployeeAccountPolicyTests
{
    private static readonly EmployeeMoveFacts Move = new(
        IsOwnAccount: false, TargetPositionArchived: false, LeavesSuperadministratorPosition: false, EntersSuperadministratorPosition: false,
        ActorIsSuperadministrator: false, LosesLastSuperadministrator: false, LosesLastAdministrator: false);

    [Theory]
    [InlineData(null, "Identity.PositionNotFound")]
    [InlineData(true, "SS500")]
    [InlineData(false, null)]
    public void A_position_must_exist_and_be_active(bool? archived, string? code) =>
        OrganisationPolicy.PositionAvailable(archived)?.Code.ShouldBe(code);

    [Fact]
    public void Hiring_needs_an_available_position_and_only_a_superadministrator_hires_into_its_position()
    {
        OrganisationPolicy.EmployeeHire(positionArchived: null, intoSuperadministratorPosition: true, actorIsSuperadministrator: false)
            .ShouldBe(OrganisationErrors.PositionNotFound, "the position is checked first");
        OrganisationPolicy.EmployeeHire(false, intoSuperadministratorPosition: true, actorIsSuperadministrator: false).ShouldBe(RoleErrors.SuperadministratorOnly);
        OrganisationPolicy.EmployeeHire(false, intoSuperadministratorPosition: true, actorIsSuperadministrator: true).ShouldBeNull();
        OrganisationPolicy.EmployeeHire(false, intoSuperadministratorPosition: false, actorIsSuperadministrator: false).ShouldBeNull();
    }

    [Fact]
    public void A_new_employee_needs_a_free_code_before_a_free_email()
    {
        OrganisationPolicy.EmployeeUnique(codeTaken: true, emailTaken: true).ShouldBe(OrganisationErrors.CodeTaken);
        OrganisationPolicy.EmployeeUnique(codeTaken: false, emailTaken: true).ShouldBe(OrganisationErrors.EmailTaken);
        OrganisationPolicy.EmployeeUnique(codeTaken: false, emailTaken: false).ShouldBeNull();
    }

    [Fact]
    public void An_ordinary_move_is_allowed() => OrganisationPolicy.EmployeeMove(Move).ShouldBeNull();

    [Fact]
    public void Nobody_moves_their_own_employee_even_into_a_missing_position() =>
        OrganisationPolicy.EmployeeMove(Move with { IsOwnAccount = true, TargetPositionArchived = null, LosesLastAdministrator = true })
            .ShouldBe(RoleErrors.OwnPosition);

    [Fact]
    public void A_move_into_an_archived_position_is_refused_before_the_superadministrator_rules() =>
        OrganisationPolicy.EmployeeMove(Move with { TargetPositionArchived = true, EntersSuperadministratorPosition = true })
            .ShouldBe(OrganisationErrors.PositionArchived);

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void Only_a_superadministrator_moves_someone_into_or_out_of_its_position(bool leaves, bool enters)
    {
        var facts = Move with { LeavesSuperadministratorPosition = leaves, EntersSuperadministratorPosition = enters, LosesLastSuperadministrator = leaves };

        OrganisationPolicy.EmployeeMove(facts).ShouldBe(RoleErrors.SuperadministratorOnly);
        OrganisationPolicy.EmployeeMove(facts with { ActorIsSuperadministrator = true, LosesLastSuperadministrator = false }).ShouldBeNull();
    }

    [Fact]
    public void The_last_superadministrator_keeps_the_position_and_counts_only_when_leaving_it()
    {
        var leaving = Move with { LeavesSuperadministratorPosition = true, ActorIsSuperadministrator = true, LosesLastSuperadministrator = true, LosesLastAdministrator = true };

        OrganisationPolicy.EmployeeMove(leaving).ShouldBe(RoleErrors.LastSuperadministrator, "before the last administrator");
        OrganisationPolicy.EmployeeMove(leaving with { LeavesSuperadministratorPosition = false, LosesLastAdministrator = false }).ShouldBeNull();
    }

    [Fact]
    public void The_last_administrator_is_not_moved_away() =>
        OrganisationPolicy.EmployeeMove(Move with { LosesLastAdministrator = true }).ShouldBe(OrganisationErrors.LastAdministrator);

    [Theory]
    [InlineData(true, true, true, "Identity.OwnAdministration")]
    [InlineData(false, true, true, "Identity.LastAdministrator")]
    [InlineData(false, false, true, "Identity.LastSuperadministrator")]
    [InlineData(false, false, false, null)]
    public void An_employee_leaves_unless_it_is_oneself_or_the_last_administrator_or_superadministrator(bool own, bool lastAdmin, bool lastSuper, string? code) =>
        OrganisationPolicy.EmployeeLeave(own, lastAdmin, lastSuper)?.Code.ShouldBe(code);

    [Theory]
    [InlineData(true, true, true, "Identity.EmployeeAnonymised")]
    [InlineData(false, true, true, "Identity.LastAdministrator")]
    [InlineData(false, false, true, "Identity.LastSuperadministrator")]
    [InlineData(false, false, false, null)]
    public void An_employee_is_anonymised_once_and_never_as_the_last_administrator_or_superadministrator(bool anonymised, bool lastAdmin, bool lastSuper, string? code) =>
        OrganisationPolicy.EmployeeAnonymise(anonymised, lastAdmin, lastSuper)?.Code.ShouldBe(code);

    [Fact]
    public void An_account_is_opened_for_an_active_employee_without_one()
    {
        OrganisationPolicy.AccountOpen(employeeActive: false, hasAccount: true).ShouldBe(OrganisationErrors.EmployeeInactive);
        OrganisationPolicy.AccountOpen(employeeActive: true, hasAccount: true).ShouldBe(OrganisationErrors.AccountExists);
        OrganisationPolicy.AccountOpen(employeeActive: true, hasAccount: false).ShouldBeNull();
    }

    [Fact]
    public void An_account_is_deactivated_unless_it_is_ones_own_or_the_last_superadministrators()
    {
        OrganisationPolicy.AccountDeactivate(isOwnAccount: true, losesLastSuperadministrator: true).ShouldBe(UserErrors.OwnAdministration);
        OrganisationPolicy.AccountDeactivate(isOwnAccount: false, losesLastSuperadministrator: true).ShouldBe(RoleErrors.LastSuperadministrator);
        OrganisationPolicy.AccountDeactivate(isOwnAccount: false, losesLastSuperadministrator: false).ShouldBeNull();
    }

    [Fact]
    public void An_anonymised_account_is_not_changed()
    {
        OrganisationPolicy.AccountChange(anonymised: true).ShouldBe(UserErrors.Anonymised);
        OrganisationPolicy.AccountChange(anonymised: false).ShouldBeNull();
    }

    [Fact]
    public void Rejected_passwords_name_every_validator_message() =>
        UserErrors.PasswordRejected(["Too short.", "Needs a digit."]).Description.ShouldBe("Too short. Needs a digit.");
}
