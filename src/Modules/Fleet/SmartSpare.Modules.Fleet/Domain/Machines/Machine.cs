using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.Machines;

/// <summary>PostgreSQL enum <c>fleet.machine_status</c>.</summary>
internal enum MachineStatus
{
    Active,

    /// <summary>Idle, e.g. out of season; behaves as active, the due list flags it (ADR 0025 amendment of 29 November 2026).</summary>
    Inactive,

    /// <summary>Out of service for good: the archived state of the catalogue record.</summary>
    Decommissioned,
}

/// <summary>
/// A customer machine of the installed base (aggregate root, ADR 0013) on the shared master-data mechanism (PR 7l2b,
/// STAGE_7_PLAN 3.5): the VIN is the code, the name is derived from the model and the year by the database (never sent
/// by a client), and an optional fleet label ("Combine #2"), unique per customer, is shown in its place when set.
/// Archiving is decommissioning: the database sets the status <c>decommissioned</c> on archive and <c>active</c> on
/// restore, and a CHECK keeps the two together. <c>inactive</c> is set by the user and changes nothing but a flag on the
/// due list: readings, drafts and service orders work as for an active machine; only a decommissioned machine refuses
/// them (ADR 0025 amendment). The odometer (<see cref="CurrentEngineHours"/>, <see cref="EngineHoursReadAt"/>) is written
/// only by the reading trigger; <see cref="CheckReading"/> applies the rules of <c>fleet.trg_engine_hours_validate</c>
/// first, so the user gets a readable answer before the database is touched (STAGE_6_PLAN section 3.1).
/// </summary>
internal sealed partial class Machine : MasterRecord<long>
{
    /// <summary>Clock tolerance of <c>ck_engine_hours_reading_not_future</c>.</summary>
    public static readonly TimeSpan FutureTolerance = TimeSpan.FromMinutes(5);

    public const int MaxFleetLabelLength = 40;

    public static readonly Error InvalidVin = Error.Validation("Fleet.InvalidVin", "A VIN has 8 to 20 capital letters or digits.");

    public static readonly Error InvalidYear = Error.Validation("Fleet.InvalidManufactureYear", "The year of manufacture is 1950 to 2100.");

    public static readonly Error InvalidCommissioning = Error.Validation(
        "Fleet.InvalidCommissioning", "The machine cannot be commissioned before the year it was made.");

    public static readonly Error InvalidReference = Error.Validation("Fleet.InvalidMachineReference", "Choose the model, customer, operating condition and home hub.");

    public static readonly Error InvalidStatus = Error.Validation(
        "Fleet.InvalidMachineStatus", "A machine is active or inactive; it is decommissioned by archiving it.");

    public static readonly Error InvalidFleetLabel = Error.Validation(
        "Fleet.InvalidFleetLabel", $"The fleet label has at most {MaxFleetLabelLength} characters, or is empty.");

    private Machine()
    {
    }

    private Machine(string vin, MachineProfile profile)
        : base(vin, vin) => Apply(profile);   // the database replaces the name with the model and the year

    /// <summary>For tests of the reading rules: a machine as loaded from the database.</summary>
    internal Machine(long id, string vin, int modelId, long customerId, short operatingConditionId, short homeWarehouseId,
        short manufactureYear, MachineStatus status = MachineStatus.Active, DateOnly? commissionedOn = null)
        : base(vin, vin)
    {
        Id = id;
        Apply(new MachineProfile(modelId, customerId, operatingConditionId, homeWarehouseId, manufactureYear, commissionedOn, null,
            status == MachineStatus.Inactive ? MachineStatus.Inactive : MachineStatus.Active));
        Status = status;
    }

    /// <summary>The VIN, the catalogue code.</summary>
    public string Vin => Code;

    public int ModelId { get; private set; }

    public long CustomerId { get; private set; }

    public short OperatingConditionId { get; private set; }

    /// <summary>The hub where the machine's service kits are reserved.</summary>
    public short HomeWarehouseId { get; private set; }

    public short ManufactureYear { get; private set; }

    public DateOnly? CommissionedOn { get; private set; }

    /// <summary>The customer's own name for the machine, e.g. "Combine #2"; unique per customer when set.</summary>
    public string? FleetLabel { get; private set; }

    /// <summary>Latest odometer value; maintained by the reading trigger.</summary>
    public decimal CurrentEngineHours { get; private set; }

    /// <summary>Time of the latest reading; maintained by the reading trigger.</summary>
    public DateTimeOffset? EngineHoursReadAt { get; private set; }

    public MachineStatus Status { get; private set; }

    /// <summary>Readings, drafts and service orders are accepted: anything but decommissioned.</summary>
    public bool InService => Status != MachineStatus.Decommissioned;

    public static Result<string> NormaliseCode(string? vin) => MasterRecordRules.NormaliseCode(vin, VinPattern(), InvalidVin);

    public static Result<MachineStatus> ParseStatus(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "active" => MachineStatus.Active,
        "inactive" => MachineStatus.Inactive,
        _ => InvalidStatus,
    };

    public static Result<Machine> Create(string? vin, MachineProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var code = NormaliseCode(vin);
        if (code.IsFailure)
        {
            return code.Error;
        }

        var checkedProfile = Check(profile);
        return checkedProfile.IsFailure ? checkedProfile.Error : new Machine(code.Value, checkedProfile.Value);
    }

    /// <summary>
    /// Changes everything but the VIN and the odometer; <see langword="true"/> if anything changed. The status is active or
    /// inactive here; a decommissioned machine is restored first (the restore makes it active).
    /// </summary>
    public Result<bool> Update(MachineProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var checkedProfile = Check(profile);
        if (checkedProfile.IsFailure)
        {
            return checkedProfile.Error;
        }

        if (IsArchived)
        {
            return CatalogErrors.Archived("machine");
        }

        var next = checkedProfile.Value;
        var changed = ModelId != next.ModelId || CustomerId != next.CustomerId || OperatingConditionId != next.OperatingConditionId
                      || HomeWarehouseId != next.HomeWarehouseId || ManufactureYear != next.ManufactureYear
                      || CommissionedOn != next.CommissionedOn || FleetLabel != next.FleetLabel || Status != next.Status;
        Apply(next);
        return changed;
    }

    /// <summary>
    /// UC02 step 3 and A1: may a reading of <paramref name="hours"/> taken at <paramref name="readAt"/> follow
    /// <paramref name="lastReading"/>? Mirrors <c>fleet.trg_engine_hours_validate</c> (SS100–SS103) and
    /// <c>ck_engine_hours_reading_not_future</c>. An inactive machine accepts readings; a decommissioned one does not.
    /// </summary>
    public Result CheckReading(decimal hours, DateTimeOffset readAt, EngineHoursReading? lastReading, DateTimeOffset now)
    {
        var value = EngineHours.Create(hours);
        if (value.IsFailure)
        {
            return value.Error;
        }

        if (!InService)
        {
            return FleetErrors.MachineNotActive;
        }

        if (readAt > now + FutureTolerance)
        {
            return FleetErrors.ReadingInFuture;
        }

        if (lastReading is null)
        {
            return Result.Success();
        }

        if (readAt <= lastReading.ReadAt)
        {
            return FleetErrors.ReadingOutOfOrder;
        }

        if (hours < lastReading.ReadingHours)
        {
            return FleetErrors.ReadingDecreased;
        }

        // An engine cannot run more hours than wall-clock time has passed (at most 24 h per day).
        var elapsedHours = (decimal)(readAt - lastReading.ReadAt).TotalHours;
        return hours - lastReading.ReadingHours > elapsedHours
            ? FleetErrors.ReadingImplausible
            : Result.Success();
    }

    private static Result<MachineProfile> Check(MachineProfile profile)
    {
        if (profile.ModelId <= 0 || profile.CustomerId <= 0 || profile.OperatingConditionId <= 0 || profile.HomeWarehouseId <= 0)
        {
            return InvalidReference;
        }

        if (profile.ManufactureYear is < 1950 or > 2100)
        {
            return InvalidYear;
        }

        if (profile.CommissionedOn is { } commissioned && commissioned.Year < profile.ManufactureYear)
        {
            return InvalidCommissioning;
        }

        if (profile.Status == MachineStatus.Decommissioned || !Enum.IsDefined(profile.Status))
        {
            return InvalidStatus;
        }

        var label = string.IsNullOrWhiteSpace(profile.FleetLabel) ? null : profile.FleetLabel.Trim();
        return label is { Length: > MaxFleetLabelLength } ? InvalidFleetLabel : profile with { FleetLabel = label };
    }

    private void Apply(MachineProfile profile)
    {
        ModelId = profile.ModelId;
        CustomerId = profile.CustomerId;
        OperatingConditionId = profile.OperatingConditionId;
        HomeWarehouseId = profile.HomeWarehouseId;
        ManufactureYear = profile.ManufactureYear;
        CommissionedOn = profile.CommissionedOn;
        FleetLabel = profile.FleetLabel;
        Status = profile.Status;
    }

    [GeneratedRegex("^[A-Z0-9]{8,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex VinPattern();
}

/// <summary>Everything of a machine a user may change: not the VIN, not the derived name, not the odometer.</summary>
internal sealed record MachineProfile(
    int ModelId, long CustomerId, short OperatingConditionId, short HomeWarehouseId, short ManufactureYear, DateOnly? CommissionedOn,
    string? FleetLabel, MachineStatus Status);
