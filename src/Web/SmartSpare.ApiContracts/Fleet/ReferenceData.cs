using System.ComponentModel;

namespace SmartSpare.ApiContracts.Fleet;

/// <summary>A machine type of the Platform reference data (<c>ref.machine_type</c>), for the machine model picker.</summary>
[Description("A kind of agricultural machine, e.g. a combine harvester. Reference data, read-only.")]
public sealed record MachineTypeDto(
    [property: Description("Machine type id, as machine models refer to it.")] short Id,
    [property: Description("Business key, e.g. COMBINE.")] string Code,
    [property: Description("Name, e.g. Combine harvester.")] string Name);

/// <summary>An operating condition of the Platform reference data (<c>ref.operating_condition</c>), for the machine editor.</summary>
[Description("How hard a machine works, which shortens the OEM service intervals. Reference data, read-only.")]
public sealed record OperatingConditionDto(
    [property: Description("Operating condition id, as machines refer to it.")] short Id,
    [property: Description("Business key, e.g. SEVERE_DUST.")] string Code,
    [property: Description("Name, e.g. Severe dust (harvest, dry tillage).")] string Name,
    [property: Description("Factor applied to the OEM engine-hour interval, above 0 and at most 1 (1 = normal).")] decimal IntervalFactor);
