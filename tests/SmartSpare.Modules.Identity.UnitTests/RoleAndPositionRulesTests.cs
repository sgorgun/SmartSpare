using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Modules.Identity.Domain;
using SmartSpare.Modules.Identity.Domain.Organisation;
using SmartSpare.Modules.Identity.Features.Organisation;

namespace SmartSpare.Modules.Identity;

/// <summary>
/// Rules of roles and positions that only the host tests reached before (9n coverage pass): the description limits, the
/// "customised" mark of a seeded role and the confirmation of an upgrade, and the paging rules of the organisation lists.
/// </summary>
public sealed class RoleAndPositionRulesTests
{
    [Fact]
    public void A_role_or_position_description_longer_than_the_limit_is_refused()
    {
        Role.Create("CLERK", "Clerk", new string('d', Role.MaxDescriptionLength + 1), [], Permissions.Exists).Error.Code
            .ShouldBe("Identity.InvalidDescription");
        Position.Create("CLERK", "Clerk", new string('d', Position.MaxDescriptionLength + 1), []).Error.Code
            .ShouldBe("Identity.InvalidDescription");
        Role.Create("CLERK", "Clerk", new string('d', Role.MaxDescriptionLength), [], Permissions.Exists).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_role_back_at_its_shipped_permissions_drops_its_pending_upgrade_and_has_nothing_to_confirm()
    {
        var role = Role.Create("CLERK", "Clerk", null, [Permissions.Inventory.Part.View], Permissions.Exists).Value;

        role.MarkCustomised(true);
        role.IsCustomised.ShouldBeTrue();
        role.MarkCustomised(false);

        role.IsCustomised.ShouldBeFalse();
        role.UpgradePending.ShouldBeNull();
        role.ConfirmUpgrade().Error.Code.ShouldBe("Identity.NoUpgradePending", "only a pending upgrade can be confirmed");
    }

    [Theory]
    [InlineData(null, 1, 25, true)]
    [InlineData("north", 1, 100, true)]
    [InlineData(null, 0, 25, false)]   // pages start at 1
    [InlineData(null, 1, 0, false)]
    [InlineData(null, 1, 101, false)]  // at most 100 rows
    public void The_organisation_lists_page_within_their_limits(string? search, int page, int pageSize, bool valid)
    {
        new ListPositionsQueryValidator().Validate(new ListPositionsQuery(search, false, page, pageSize)).IsValid.ShouldBe(valid);
        new ListEmployeesQueryValidator().Validate(new ListEmployeesQuery(search, null, false, page, pageSize)).IsValid.ShouldBe(valid);
    }

    [Fact]
    public void A_list_search_is_at_most_fifty_characters()
    {
        var search = new string('s', 51);

        new ListPositionsQueryValidator().Validate(new ListPositionsQuery(search, false, 1, 25)).IsValid.ShouldBeFalse();
        new ListEmployeesQueryValidator().Validate(new ListEmployeesQuery(search, null, false, 1, 25)).IsValid.ShouldBeFalse();
    }
}

/// <summary>An employee's dates and identity (ADR 0026): leaving never precedes hiring, whichever date moves.</summary>
public sealed class EmployeeDateRulesTests
{
    [Fact]
    public void Moving_the_hire_date_after_the_leaving_date_is_refused()
    {
        var employee = Employee.Create(Guid.NewGuid(), "E0051", new EmployeeDetails("Rūta", null, null, 2, new DateOnly(2026, 1, 5))).Value;
        employee.Archive(new DateOnly(2026, 6, 30), DateTimeOffset.UtcNow, null).IsSuccess.ShouldBeTrue();

        employee.Update(new EmployeeDetails("Rūta", null, null, 2, new DateOnly(2026, 7, 1))).Error.Code
            .ShouldBe(OrganisationErrors.LeftBeforeHired.Code);
        employee.HiredOn.ShouldBe(new DateOnly(2026, 1, 5), "a refused change leaves the record as it was");
    }

    [Fact]
    public void Archiving_an_employee_who_already_left_changes_nothing()
    {
        var employee = Employee.Create(Guid.NewGuid(), "E0052", new EmployeeDetails("Paulius", null, null, 2, null)).Value;
        employee.Archive(new DateOnly(2026, 6, 30), DateTimeOffset.UtcNow, null).IsSuccess.ShouldBeTrue();

        employee.Archive(new DateOnly(2026, 9, 30), DateTimeOffset.UtcNow, null).IsSuccess.ShouldBeTrue();

        employee.LeftOn.ShouldBe(new DateOnly(2026, 6, 30), "the first leaving date stays");
    }

    [Fact]
    public void An_employee_needs_an_identifier()
    {
        Should.Throw<ArgumentException>(() => Employee.Create(Guid.Empty, "E0053", new EmployeeDetails("Ieva", null, null, 2, null)));
    }
}
