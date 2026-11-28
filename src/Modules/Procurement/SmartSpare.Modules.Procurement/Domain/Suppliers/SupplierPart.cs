using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// A part a supplier offers (<c>procurement.supplier_part</c>, PR 7k3a, ADR 0030 decision 3): the supplier's part number,
/// minimum order quantity, pack size and lead time, and whether it is the part's primary supplier. Part suppliers are
/// archived, never deleted, because purchase-order lines refer to them; an archived part supplier is never primary.
/// At most one active part supplier per part is primary (partial unique index); making one primary demotes the other in
/// the same transaction.
/// </summary>
internal sealed class SupplierPart
{
    public const short MaxLeadTimeDays = 365;

    public static readonly Error InvalidQuantities = Error.Validation(
        "Procurement.InvalidQuantities", "The minimum order quantity and the pack size are positive, and the minimum order quantity is a multiple of the pack size.");

    public static readonly Error InvalidLeadTime = Error.Validation("Procurement.InvalidLeadTime", "The lead time is 1 to 365 days.");

    public static readonly Error InvalidPartNumber = Error.Validation("Procurement.InvalidSupplierPartNumber", "The supplier's part number has up to 40 characters.");

    public static readonly Error ArchivedNeverPrimary = Error.BusinessRule("SS500", "An archived part supplier cannot be the primary supplier; restore it first.");

    private SupplierPart()
    {
    }

    private SupplierPart(int supplierId, long partId, SupplyTerms terms)
    {
        SupplierId = supplierId;
        PartId = partId;
        Apply(terms);
    }

    public long Id { get; private set; }

    public int SupplierId { get; private set; }

    public long PartId { get; private set; }

    public string? SupplierPartNumber { get; private set; }

    public decimal Moq { get; private set; }

    public decimal PackSize { get; private set; }

    public short LeadTimeDays { get; private set; }

    /// <summary>The part's primary supplier (column <c>is_preferred</c>), whose lead time stage 8 uses.</summary>
    public bool IsPrimary { get; private set; }

    public bool IsArchived { get; private set; }

    public DateTimeOffset? ArchivedAt { get; private set; }

    public Guid? ArchivedBy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Result<SupplierPart> Create(int supplierId, long partId, SupplyTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var checkedTerms = Check(terms);
        return checkedTerms.IsFailure ? checkedTerms.Error : new SupplierPart(supplierId, partId, checkedTerms.Value);
    }

    /// <summary>Changes the conditions; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Change(SupplyTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var checkedTerms = Check(terms);
        if (checkedTerms.IsFailure)
        {
            return checkedTerms.Error;
        }

        var next = checkedTerms.Value;
        var changed = SupplierPartNumber != next.SupplierPartNumber || Moq != next.Moq || PackSize != next.PackSize || LeadTimeDays != next.LeadTimeDays;
        Apply(next);
        return changed;
    }

    /// <summary>Makes this the part's primary supplier; the caller demotes the previous one first (one primary per part).</summary>
    public Result<bool> MakePrimary()
    {
        if (IsArchived)
        {
            return ArchivedNeverPrimary;
        }

        var changed = !IsPrimary;
        IsPrimary = true;
        return changed;
    }

    /// <summary>Stops being the part's primary supplier (the part then has none until another is made primary).</summary>
    public bool Demote()
    {
        var changed = IsPrimary;
        IsPrimary = false;
        return changed;
    }

    /// <summary>Archives the part supplier; an archived part supplier is never primary.</summary>
    public bool Archive(DateTimeOffset at, Guid? by)
    {
        if (IsArchived)
        {
            return false;
        }

        IsArchived = true;
        IsPrimary = false;
        ArchivedAt = at;
        ArchivedBy = by;
        return true;
    }

    public bool Restore()
    {
        if (!IsArchived)
        {
            return false;
        }

        IsArchived = false;
        ArchivedAt = null;
        ArchivedBy = null;
        return true;
    }

    private static Result<SupplyTerms> Check(SupplyTerms terms)
    {
        var number = string.IsNullOrWhiteSpace(terms.SupplierPartNumber) ? null : terms.SupplierPartNumber.Trim();
        if (number is { Length: > 40 })
        {
            return InvalidPartNumber;
        }

        if (terms.Moq <= 0 || terms.PackSize <= 0 || terms.Moq % terms.PackSize != 0 || decimal.Round(terms.Moq, 3) != terms.Moq
            || decimal.Round(terms.PackSize, 3) != terms.PackSize)
        {
            return InvalidQuantities;
        }

        return terms.LeadTimeDays is < 1 or > MaxLeadTimeDays ? InvalidLeadTime : terms with { SupplierPartNumber = number };
    }

    private void Apply(SupplyTerms terms)
    {
        SupplierPartNumber = terms.SupplierPartNumber;
        Moq = terms.Moq;
        PackSize = terms.PackSize;
        LeadTimeDays = terms.LeadTimeDays;
    }
}

/// <summary>The supply conditions of a part supplier.</summary>
internal sealed record SupplyTerms(string? SupplierPartNumber, decimal Moq, decimal PackSize, short LeadTimeDays);
