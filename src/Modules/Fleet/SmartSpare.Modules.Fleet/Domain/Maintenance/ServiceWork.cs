using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.Maintenance;

/// <summary>
/// A service work (<c>fleet.service_work</c>, STAGE_7_PLAN 3.5, PR 7m1): an operation such as "Engine oil change" with an
/// operation code (<c>ENG-OIL</c>), norm hours for the mechanic, the machines it applies to (one model, one brand, or any
/// machine when neither is set) and its standard kit of parts. Maintenance plans and service orders are made of works
/// (4.3, PR 7m2); a changed kit applies to the next drafts, never to existing orders.
/// </summary>
internal sealed partial class ServiceWork : MasterRecord<int>
{
    /// <summary>Length of <c>name</c>.</summary>
    public const int MaxNameLength = 120;

    /// <summary>The largest norm hours, <c>numeric(5,2)</c>.</summary>
    public const decimal MaxNormHours = 999.99m;

    /// <summary>The largest kit quantity, <c>numeric(12,3)</c>.</summary>
    public const decimal MaxQuantity = 999_999_999.999m;

    /// <summary>Lines of one standard kit.</summary>
    public const int MaxKitLines = 50;

    public static readonly Error InvalidCode = Error.Validation(
        "Fleet.InvalidServiceWorkCode", "An operation code has 2 to 20 capital letters, digits or hyphens, e.g. ENG-OIL.");

    public static readonly Error InvalidNormHours = Error.Validation(
        "Fleet.InvalidNormHours", "Norm hours are above 0 and at most 999.99, with at most two decimals.");

    public static readonly Error ModelOrBrand = Error.Validation(
        "Fleet.ServiceWorkModelOrBrand", "A service work applies to one model or one brand, not both; leave both empty for any machine.");

    public static readonly Error InvalidKitLine = Error.Validation(
        "Fleet.InvalidKitLine", "Every kit line needs a part and a quantity above 0 with at most three decimals.");

    public static readonly Error DuplicateKitPart = Error.Validation("Fleet.DuplicateKitPart", "A part appears only once in a kit; add up its quantity instead.");

    public static readonly Error KitTooLong = Error.Validation("Fleet.KitTooLong", $"A standard kit has at most {MaxKitLines} lines.");

    private readonly List<ServiceWorkPart> _parts = [];

    private ServiceWork()
    {
    }

    private ServiceWork(string code, string name, decimal normHours, int? modelId, short? brandId)
        : base(code, name)
    {
        NormHours = normHours;
        ModelId = modelId;
        BrandId = brandId;
    }

    /// <summary>Hours a mechanic needs for the work, above 0 and at most 999.99.</summary>
    public decimal NormHours { get; private set; }

    /// <summary>
    /// Set by the 7m2 data migration on a work converted from a plan whose norm hours were not known (ADR 0025
    /// amendment): the value is a placeholder until someone confirms or changes it. Any save clears it.
    /// </summary>
    public bool NormHoursReview { get; private set; }

    /// <summary>The machine model it applies to, or <see langword="null"/>.</summary>
    public int? ModelId { get; private set; }

    /// <summary>The brand it applies to (Inventory's id, named by Fleet's brand copy), or <see langword="null"/>.</summary>
    public short? BrandId { get; private set; }

    /// <summary>The standard kit, one line per part.</summary>
    public IReadOnlyList<ServiceWorkPart> Parts => _parts;

    public static Result<string> NormaliseCode(string? code) => MasterRecordRules.NormaliseCode(code, CodePattern(), InvalidCode);

    public static Result<ServiceWork> Create(string? code, string? name, decimal normHours, int? modelId, short? brandId, IEnumerable<KitLine> kit)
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

        var lines = Check(normHours, modelId, brandId, kit);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var work = new ServiceWork(normalisedCode.Value, normalisedName.Value, normHours, NullIfZero(modelId), NullIfZero(brandId));
        work._parts.AddRange(lines.Value.Select(l => new ServiceWorkPart(l.PartId, l.Quantity)));
        return work;
    }

    /// <summary>
    /// Changes everything but the code; <see langword="true"/> if anything changed. Saving also confirms the norm hours
    /// of a work marked for review, so a save with the same values is a change while the mark is set.
    /// </summary>
    public Result<bool> Update(string? name, decimal normHours, int? modelId, short? brandId, IEnumerable<KitLine> kit)
    {
        var lines = Check(normHours, modelId, brandId, kit);
        if (lines.IsFailure)
        {
            return lines.Error;
        }

        var renamed = Rename(name, MaxNameLength);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        modelId = NullIfZero(modelId);
        brandId = NullIfZero(brandId);
        // Saving the work confirms its norm hours, whether or not they changed (ADR 0025 amendment, 7m2).
        var changed = renamed.Value || NormHours != normHours || ModelId != modelId || BrandId != brandId || NormHoursReview;
        NormHoursReview = false;
        NormHours = normHours;
        ModelId = modelId;
        BrandId = brandId;
        return ReplaceKit(lines.Value) || changed;
    }

    /// <summary>
    /// Brings the kit to <paramref name="lines"/> by changing, removing and adding lines in place, so a part that stays
    /// keeps its row (the key is the work and the part).
    /// </summary>
    private bool ReplaceKit(IReadOnlyList<KitLine> lines)
    {
        var wanted = lines.ToDictionary(l => l.PartId, l => l.Quantity);
        var changed = _parts.RemoveAll(p => !wanted.ContainsKey(p.PartId)) > 0;
        foreach (var part in _parts)
        {
            changed |= part.SetQuantity(wanted[part.PartId]);
        }

        foreach (var line in lines.Where(l => _parts.TrueForAll(p => p.PartId != l.PartId)))
        {
            _parts.Add(new ServiceWorkPart(line.PartId, line.Quantity));
            changed = true;
        }

        return changed;
    }

    private static Result<IReadOnlyList<KitLine>> Check(decimal normHours, int? modelId, short? brandId, IEnumerable<KitLine> kit)
    {
        ArgumentNullException.ThrowIfNull(kit);
        if (normHours <= 0 || normHours > MaxNormHours || decimal.Round(normHours, 2) != normHours)
        {
            return InvalidNormHours;
        }

        if (NullIfZero(modelId) is not null && NullIfZero(brandId) is not null)
        {
            return ModelOrBrand;
        }

        IReadOnlyList<KitLine> lines = [.. kit];
        if (lines.Count > MaxKitLines)
        {
            return KitTooLong;
        }

        if (lines.Any(l => l.PartId <= 0 || l.Quantity <= 0 || l.Quantity > MaxQuantity || decimal.Round(l.Quantity, 3) != l.Quantity))
        {
            return InvalidKitLine;
        }

        return lines.Select(l => l.PartId).Distinct().Count() != lines.Count ? DuplicateKitPart : Result.Success(lines);
    }

    private static int? NullIfZero(int? value) => value is null or 0 ? null : value;

    private static short? NullIfZero(short? value) => value is null or 0 ? null : value;

    [GeneratedRegex("^[A-Z0-9-]{2,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}

/// <summary>One part of a service work's standard kit (<c>fleet.service_work_part</c>).</summary>
internal sealed class ServiceWorkPart
{
    private ServiceWorkPart()
    {
    }

    public ServiceWorkPart(long partId, decimal quantity)
    {
        PartId = partId;
        Quantity = quantity;
    }

    /// <summary>Inventory part id, from Fleet's part copy.</summary>
    public long PartId { get; private set; }

    public decimal Quantity { get; private set; }

    /// <summary>Sets the quantity; <see langword="true"/> if it changed.</summary>
    public bool SetQuantity(decimal quantity)
    {
        var changed = Quantity != quantity;
        Quantity = quantity;
        return changed;
    }
}

/// <summary>A wanted kit line: part and quantity.</summary>
internal readonly record struct KitLine(long PartId, decimal Quantity);
