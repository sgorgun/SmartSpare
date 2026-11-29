using System.ComponentModel;
using FluentValidation;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.ApiContracts.Fleet;

/// <summary>A machine model (catalogue, ADR 0025; STAGE_7_PLAN 3.5).</summary>
[Description("A model of agricultural machine, e.g. CLAAS Lexion 8900.")]
public sealed record MachineModelDto(
    [property: Description("Machine model id.")] int Id,
    [property: Description("Business key, e.g. CL-LEX-8900.")] string Code,
    [property: Description("Model name, e.g. Lexion 8900.")] string Name,
    [property: Description("Brand (Inventory brand id; the brands lookup names it).")] short BrandId,
    [property: Description("Machine type (ref.machine_type id).")] short MachineTypeId,
    [property: Description("Archived models stay on machines but cannot be chosen.")] bool IsArchived,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of creating or changing a machine model.</summary>
[Description("A machine model to create or change.")]
public sealed record MachineModelWrite(
    [property: Description("Business key: 2 to 20 capital letters, digits or hyphens, e.g. CL-LEX-8900. Fixed after creation except for an administrator.")] string Code,
    [property: Description("Model name, up to 80 characters, unique per brand.")] string Name,
    [property: Description("Brand (Inventory brand id); an archived brand cannot be chosen (422 SS500).")] short BrandId,
    [property: Description("Machine type (ref.machine_type id); an unknown one is 422 Database.ForeignKeyViolation.")] short MachineTypeId) : ICatalogWrite;

public sealed class MachineModelWriteValidator : AbstractValidator<MachineModelWrite>
{
    public MachineModelWriteValidator()
    {
        RuleFor(m => m.Code).NotEmpty().Matches("^[A-Za-z0-9-]{2,20}$").WithMessage("Use 2 to 20 letters, digits or hyphens, e.g. CL-LEX-8900.");
        RuleFor(m => m.Name).NotEmpty().MaximumLength(80);
        RuleFor(m => m.BrandId).GreaterThan((short)0).WithMessage("Choose the brand.");
        RuleFor(m => m.MachineTypeId).GreaterThan((short)0).WithMessage("Choose the machine type.");
    }
}
