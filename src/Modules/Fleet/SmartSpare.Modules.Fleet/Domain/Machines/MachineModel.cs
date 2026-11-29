using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.Machines;

/// <summary>
/// A machine model (<c>fleet.machine_model</c>, STAGE_7_PLAN 3.5, PR 7l2a) on the shared master-data mechanism: a code
/// such as <c>CL-LEX-8900</c>, the model name ("Lexion 8900", in <c>model_name</c>), the brand (Inventory's id, named by
/// Fleet's brand copy, ADR 0029) and the machine type (<c>ref.machine_type</c>). An archived brand cannot be chosen (the
/// database refuses it, SS500), and a model that machines still use cannot be archived (SS501).
/// </summary>
internal sealed partial class MachineModel : MasterRecord<int>
{
    /// <summary>Length of <c>model_name</c>.</summary>
    public const int MaxNameLength = 80;

    public static readonly Error InvalidCode = Error.Validation(
        "Fleet.InvalidMachineModelCode", "A machine model code has 2 to 20 capital letters, digits or hyphens, e.g. CL-LEX-8900.");

    public static readonly Error InvalidBrand = Error.Validation("Fleet.InvalidMachineModelBrand", "Choose the brand of the model.");

    public static readonly Error InvalidType = Error.Validation("Fleet.InvalidMachineType", "Choose the machine type of the model.");

    private MachineModel()
    {
    }

    private MachineModel(string code, string name, short brandId, short machineTypeId)
        : base(code, name)
    {
        BrandId = brandId;
        MachineTypeId = machineTypeId;
    }

    /// <summary>Inventory brand id; Fleet's brand copy names it.</summary>
    public short BrandId { get; private set; }

    /// <summary>Reference to <c>ref.machine_type</c>.</summary>
    public short MachineTypeId { get; private set; }

    public static Result<string> NormaliseCode(string? code) => MasterRecordRules.NormaliseCode(code, CodePattern(), InvalidCode);

    public static Result<MachineModel> Create(string? code, string? name, short brandId, short machineTypeId)
    {
        var normalisedCode = NormaliseCode(code);
        if (normalisedCode.IsFailure)
        {
            return normalisedCode.Error;
        }

        var normalisedName = MasterRecordRules.NormaliseName(name, MaxNameLength);
        if (normalisedName.IsFailure)
        {
            return normalisedName.Error;
        }

        var references = Check(brandId, machineTypeId);
        return references.IsFailure ? references.Error : new MachineModel(normalisedCode.Value, normalisedName.Value, brandId, machineTypeId);
    }

    /// <summary>Changes everything but the code; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Update(string? name, short brandId, short machineTypeId)
    {
        var references = Check(brandId, machineTypeId);
        if (references.IsFailure)
        {
            return references.Error;
        }

        var renamed = Rename(name, MaxNameLength);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var changed = renamed.Value || BrandId != brandId || MachineTypeId != machineTypeId;
        BrandId = brandId;
        MachineTypeId = machineTypeId;
        return changed;
    }

    private static Result Check(short brandId, short machineTypeId)
    {
        if (brandId <= 0)
        {
            return InvalidBrand;
        }

        return machineTypeId <= 0 ? InvalidType : Result.Success();
    }

    [GeneratedRegex("^[A-Z0-9-]{2,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}
