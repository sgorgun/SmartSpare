using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Features.MachineModels;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>Machine models (STAGE_7_PLAN 3.5, PR 7l2a): the record's rules and the catalogue's write mapping.</summary>
public sealed class MachineModelTests
{
    [Fact]
    public void A_model_is_created_with_a_normalised_code_and_a_trimmed_name()
    {
        var model = MachineModel.Create(" cl-lex-8900 ", " Lexion 8900 ", 1, 2).Value;

        model.Code.ShouldBe("CL-LEX-8900");
        model.Name.ShouldBe("Lexion 8900");
        model.BrandId.ShouldBe((short)1);
        model.MachineTypeId.ShouldBe((short)2);
    }

    [Theory]
    [InlineData("C")]
    [InlineData("CL LEX")]
    [InlineData("CL-LEXION-8900-HYBRID-X")]
    [InlineData(null)]
    public void The_code_has_2_to_20_capitals_digits_or_hyphens(string? code) =>
        MachineModel.Create(code, "Lexion 8900", 1, 1).Error.ShouldBe(MachineModel.InvalidCode);

    [Fact]
    public void The_name_has_at_most_80_characters() =>
        MachineModel.Create("CL-LEX-8900", new string('x', 81), 1, 1).Error.ShouldBe(CatalogErrors.InvalidName);

    [Fact]
    public void Brand_and_type_are_required()
    {
        MachineModel.Create("CL-LEX-8900", "Lexion 8900", 0, 1).Error.ShouldBe(MachineModel.InvalidBrand);
        MachineModel.Create("CL-LEX-8900", "Lexion 8900", 1, 0).Error.ShouldBe(MachineModel.InvalidType);
    }

    [Fact]
    public void Update_reports_whether_anything_changed_and_a_refused_one_changes_nothing()
    {
        var model = MachineModel.Create("CL-LEX-8900", "Lexion 8900", 1, 1).Value;

        model.Update("Lexion 8900", 1, 1).Value.ShouldBeFalse();
        model.Update("Lexion 8900 TT", 1, 1).Value.ShouldBeTrue();
        model.Update("Lexion 8900 TT", 2, 1).Value.ShouldBeTrue();
        model.Update("Other", 2, 0).Error.ShouldBe(MachineModel.InvalidType);

        model.Name.ShouldBe("Lexion 8900 TT");
        model.BrandId.ShouldBe((short)2);
    }

    [Fact]
    public void The_catalogue_maps_the_api_write()
    {
        var write = new MachineModelWrite("jd-8r-410", "8R 410", 2, 1);

        var model = MachineModelCatalog.Definition.Create(write).Value;
        MachineModelCatalog.Definition.Update(model, write with { MachineTypeId = 3 }).Value.ShouldBeTrue();

        model.Code.ShouldBe("JD-8R-410");
        model.MachineTypeId.ShouldBe((short)3);
        new MachineModelWriteValidator().Validate(write with { BrandId = 0 }).IsValid.ShouldBeFalse();
        new MachineModelWriteValidator().Validate(write).IsValid.ShouldBeTrue();
    }

    [Fact]
    public void A_rename_to_an_empty_name_is_refused_and_keeps_the_name()
    {
        var model = MachineModel.Create("CL-LEX-8900", "Lexion 8900", 1, 2).Value;

        model.Update(" ", 1, 2).Error.ShouldBe(CatalogErrors.InvalidName);
        model.Name.ShouldBe("Lexion 8900");
    }
}
