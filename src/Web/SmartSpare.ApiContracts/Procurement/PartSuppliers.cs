using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Procurement;

/// <summary>A part a supplier offers (ADR 0030 decision 3).</summary>
[Description("A part a supplier offers, with its conditions and today's price.")]
public sealed record SupplierPartDto(
    [property: Description("Part supplier id.")] long Id,
    [property: Description("Supplier id.")] int SupplierId,
    [property: Description("Supplier code, e.g. CLAAS-PL.")] string SupplierCode,
    [property: Description("Supplier name.")] string SupplierName,
    [property: Description("Inventory part id.")] long PartId,
    [property: Description("Brand of the part, from Procurement's copy of the catalogue; empty until the copy has the part.")] string? BrandCode,
    [property: Description("OEM part number, from the copy.")] string? OemPartNumber,
    [property: Description("Part description, from the copy.")] string? PartDescription,
    [property: Description("The supplier's own part number, if any.")] string? SupplierPartNumber,
    [property: Description("Minimum order quantity, a multiple of the pack size.")] decimal Moq,
    [property: Description("Pack size: ordered quantities are multiples of it.")] decimal PackSize,
    [property: Description("Lead time in days, 1 to 365.")] short LeadTimeDays,
    [property: Description("The part's primary supplier: its lead time is the part's lead time for forecasting.")] bool IsPrimary,
    [property: Description("Archived part suppliers stay on purchase orders but are offered no more.")] bool IsArchived,
    [property: Description("The price in effect today, if any.")] decimal? PriceToday,
    [property: Description("ISO 4217 currency of today's price.")] string? PriceCurrency,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of offering a part.</summary>
[Description("A part a supplier starts to offer.")]
public sealed record SupplierPartCreate(
    [property: Description("Inventory part id.")] long PartId,
    [property: Description("The supplier's own part number, up to 40 characters, or empty.")] string? SupplierPartNumber,
    [property: Description("Minimum order quantity: positive, a multiple of the pack size, up to 3 decimals.")] decimal Moq,
    [property: Description("Pack size: positive, up to 3 decimals.")] decimal PackSize,
    [property: Description("Lead time in days, 1 to 365.")] short LeadTimeDays,
    [property: Description("Make it the part's primary supplier (the previous primary is demoted).")] bool IsPrimary);

/// <summary>Body of changing a part supplier's conditions.</summary>
[Description("New conditions of a part supplier.")]
public sealed record SupplierPartChange(
    [property: Description("The supplier's own part number, up to 40 characters, or empty.")] string? SupplierPartNumber,
    [property: Description("Minimum order quantity: positive, a multiple of the pack size, up to 3 decimals.")] decimal Moq,
    [property: Description("Pack size: positive, up to 3 decimals.")] decimal PackSize,
    [property: Description("Lead time in days, 1 to 365.")] short LeadTimeDays);

public sealed class SupplierPartCreateValidator : AbstractValidator<SupplierPartCreate>
{
    public SupplierPartCreateValidator()
    {
        RuleFor(s => s.PartId).GreaterThan(0).WithMessage("Choose the part.");
        RuleFor(s => s.SupplierPartNumber).MaximumLength(40);
        RuleFor(s => s.PackSize).GreaterThan(0).PrecisionScale(12, 3, true);
        RuleFor(s => s.Moq).GreaterThan(0).PrecisionScale(12, 3, true)
            .Must((s, moq) => s.PackSize <= 0 || moq % s.PackSize == 0).WithMessage("The minimum order quantity is a multiple of the pack size.");
        RuleFor(s => s.LeadTimeDays).InclusiveBetween((short)1, (short)365).WithMessage("The lead time is 1 to 365 days.");
    }
}

public sealed class SupplierPartChangeValidator : AbstractValidator<SupplierPartChange>
{
    public SupplierPartChangeValidator()
    {
        RuleFor(s => s.SupplierPartNumber).MaximumLength(40);
        RuleFor(s => s.PackSize).GreaterThan(0).PrecisionScale(12, 3, true);
        RuleFor(s => s.Moq).GreaterThan(0).PrecisionScale(12, 3, true)
            .Must((s, moq) => s.PackSize <= 0 || moq % s.PackSize == 0).WithMessage("The minimum order quantity is a multiple of the pack size.");
        RuleFor(s => s.LeadTimeDays).InclusiveBetween((short)1, (short)365).WithMessage("The lead time is 1 to 365 days.");
    }
}

/// <summary>One price of a part supplier's append-only history (ADR 0030 decision 1).</summary>
[Description("A price of a part supplier: it applies from its first day until a later price starts.")]
public sealed record SupplierPriceDto(
    [property: Description("Price id.")] long Id,
    [property: Description("First day the price applies.")] DateOnly ValidFrom,
    [property: Description("Unit price, 2 decimals.")] decimal UnitPrice,
    [property: Description("ISO 4217 currency, e.g. EUR.")] string CurrencyCode,
    [property: Description("past (replaced), current (in effect today) or future (not started; may be withdrawn).")] string State);

/// <summary>Body of adding a price.</summary>
[Description("A new price. Prices are never changed: a change is a new price from a later day.")]
public sealed record SupplierPriceCreate(
    [property: Description("First day the price applies: today or later.")] DateOnly ValidFrom,
    [property: Description("Unit price: positive, 2 decimals.")] decimal UnitPrice,
    [property: Description("ISO 4217 currency; empty means the supplier's currency.")] string? CurrencyCode);

public sealed class SupplierPriceCreateValidator : AbstractValidator<SupplierPriceCreate>
{
    public SupplierPriceCreateValidator()
    {
        RuleFor(p => p.UnitPrice).GreaterThan(0).PrecisionScale(12, 2, true);
        RuleFor(p => p.CurrencyCode).Matches("^[A-Za-z]{3}$").When(p => !string.IsNullOrWhiteSpace(p.CurrencyCode))
            .WithMessage("Use the three-letter currency code, e.g. EUR, or leave it empty for the supplier's currency.");
    }
}

/// <summary>The states of a price.</summary>
public static class PriceStates
{
    public const string Past = "past";
    public const string Current = "current";
    public const string Future = "future";
}

/// <summary>The default lead time (ADR 0030 decision 4).</summary>
[Description("The lead time of a part without a primary supplier.")]
public sealed record LeadTimePolicyDto(
    [property: Description("Default lead time in days, 1 to 365.")] short DefaultLeadTimeDays,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of changing the default lead time.</summary>
[Description("A new default lead time.")]
public sealed record LeadTimePolicyWrite([property: Description("Default lead time in days, 1 to 365.")] short DefaultLeadTimeDays);

public sealed class LeadTimePolicyWriteValidator : AbstractValidator<LeadTimePolicyWrite>
{
    public LeadTimePolicyWriteValidator() =>
        RuleFor(p => p.DefaultLeadTimeDays).InclusiveBetween((short)1, (short)365).WithMessage("The default lead time is 1 to 365 days.");
}
