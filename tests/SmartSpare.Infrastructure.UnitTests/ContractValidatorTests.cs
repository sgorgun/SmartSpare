using FluentValidation.TestHelper;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Identity;
using SmartSpare.ApiContracts.Inventory;

namespace SmartSpare.Infrastructure;

/// <summary>
/// The shared validators of the HTTP contract that the form and the server both apply (ADR 0006; coverage plan,
/// STAGE_7_PLAN 12.3): responsibles, part analogues, employees and roles.
/// </summary>
public sealed class ContractValidatorTests
{
    [Fact]
    public void Responsibles_need_an_employee_and_a_role_and_at_most_fifty_entries()
    {
        var validator = new ResponsiblesRequestValidator();

        validator.TestValidate(new ResponsiblesRequest([new ResponsibleEntry(Guid.NewGuid(), "KEEPER")])).IsValid.ShouldBeTrue();
        validator.TestValidate(new ResponsiblesRequest([])).IsValid.ShouldBeTrue("an empty list clears the responsibles");
        validator.TestValidate(new ResponsiblesRequest([new ResponsibleEntry(Guid.Empty, "")])).Errors.Count.ShouldBe(2);
        validator.TestValidate(new ResponsiblesRequest([new ResponsibleEntry(Guid.NewGuid(), new string('R', 31))])).IsValid.ShouldBeFalse();
        validator.TestValidate(new ResponsiblesRequest([.. Enumerable.Range(0, ResponsiblesRequestValidator.MaxEntries + 1).Select(_ => new ResponsibleEntry(Guid.NewGuid(), "KEEPER"))]))
            .ShouldHaveValidationErrorFor(r => r.Responsibles);
    }

    [Theory]
    [InlineData(1, 2, AnalogueLinkTypes.Interchangeable, 1.0, true)]
    [InlineData(1, 2, AnalogueLinkTypes.Supersedes, 10.0, true)]
    [InlineData(0, 2, AnalogueLinkTypes.Interchangeable, 1.0, false)]
    [InlineData(1, 0, AnalogueLinkTypes.Interchangeable, 1.0, false)]
    [InlineData(1, 2, "similar", 1.0, false)]
    [InlineData(1, 2, AnalogueLinkTypes.Interchangeable, 0.0, false)]
    [InlineData(1, 2, AnalogueLinkTypes.Interchangeable, 10.5, false)]
    public void A_new_analogue_link_needs_two_parts_a_known_type_and_a_factor_up_to_ten(long part, long analogue, string type, double factor, bool valid) =>
        new PartAnalogueCreateValidator().TestValidate(new PartAnalogueCreate(part, analogue, type, (decimal)factor, null, null)).IsValid.ShouldBe(valid);

    [Fact]
    public void A_changed_analogue_link_keeps_the_type_factor_note_and_reason_rules()
    {
        var validator = new PartAnalogueUpdateValidator();

        validator.TestValidate(new PartAnalogueUpdate(AnalogueLinkTypes.Supersedes, 7, 1, new DateOnly(2026, 12, 1), null, "Supplier note")).IsValid.ShouldBeTrue();
        validator.TestValidate(new PartAnalogueUpdate("other", null, 0, new DateOnly(2026, 12, 1), new string('n', 301), new string('r', 301))).Errors.Count.ShouldBe(4);
    }

    [Theory]
    [InlineData("E0001", "Anna Muster", "anna@smartspare.example", (short)1, true)]
    [InlineData("e123456", "Anna Muster", null, (short)1, true)]
    [InlineData("X0001", "Anna Muster", null, (short)1, false)]
    [InlineData("E01", "Anna Muster", null, (short)1, false)]
    [InlineData("E0001", "", null, (short)1, false)]
    [InlineData("E0001", "Anna Muster", "not-an-address", (short)1, false)]
    [InlineData("E0001", "Anna Muster", null, (short)0, false)]
    public void A_new_employee_needs_a_number_a_name_a_position_and_a_valid_optional_email(string code, string name, string? email, short position, bool valid) =>
        new CreateEmployeeRequestValidator().TestValidate(new CreateEmployeeRequest(code, name, email, null, position, null)).IsValid.ShouldBe(valid);

    [Fact]
    public void A_changed_employee_keeps_the_name_email_phone_and_position_rules()
    {
        var validator = new UpdateEmployeeRequestValidator();

        validator.TestValidate(new UpdateEmployeeRequest("Anna Muster", null, "+370 600 00000", 2, null)).IsValid.ShouldBeTrue();
        validator.TestValidate(new UpdateEmployeeRequest("", "bad", new string('9', 31), 0, null)).Errors.Count.ShouldBe(4);
    }

    [Fact]
    public void A_new_role_needs_a_code_a_name_and_only_known_permissions()
    {
        var validator = new CreateRoleRequestValidator();

        validator.TestValidate(new CreateRoleRequest("STORE_CLERK", "Store clerk", null, [Permissions.Inventory.Stock.View])).IsValid.ShouldBeTrue();
        validator.TestValidate(new CreateRoleRequest("store clerk", "", null, ["Inventory.Stock.Fly"])).Errors.Count.ShouldBe(3);
    }
}
