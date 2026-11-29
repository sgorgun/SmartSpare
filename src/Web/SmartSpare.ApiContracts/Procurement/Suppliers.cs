using System.ComponentModel;
using FluentValidation;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.ApiContracts.Procurement;

/// <summary>A supplier (catalogue, ADR 0025 and 0030).</summary>
[Description("A company parts are bought from, e.g. CLAAS Parts Logistics.")]
public sealed record SupplierDto(
    [property: Description("Supplier id.")] int Id,
    [property: Description("Business key, e.g. CLAAS-PL.")] string Code,
    [property: Description("Display name.")] string Name,
    [property: Description("ISO 3166-1 alpha-2 country, e.g. DE.")] string CountryCode,
    [property: Description("Shared order mailbox of the company (not a person), if any.")] string? OrderEmail,
    [property: Description("Default lead time in days (1 to 365), used when a part supplier has none.")] short DefaultLeadTimeDays,
    [property: Description("ISO 4217 default currency of the supplier's prices, e.g. EUR.")] string CurrencyCode,
    [property: Description("Archived suppliers stay on purchase orders but cannot be chosen.")] bool IsArchived,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of creating or changing a supplier.</summary>
[Description("A supplier to create or change.")]
public sealed record SupplierWrite(
    [property: Description("Business key: 2 to 20 capital letters, digits or hyphens, e.g. CLAAS-PL. Fixed after creation except for an administrator.")] string Code,
    [property: Description("Display name, up to 200 characters, unique.")] string Name,
    [property: Description("ISO 3166-1 alpha-2 country, e.g. DE.")] string CountryCode,
    [property: Description("Shared order mailbox of the company, e.g. orders@supplier.example, or empty. Never a personal address.")] string? OrderEmail,
    [property: Description("Default lead time in days, 1 to 365.")] short DefaultLeadTimeDays,
    [property: Description("ISO 4217 default currency, e.g. EUR.")] string CurrencyCode) : ICatalogWrite;

public sealed class SupplierWriteValidator : AbstractValidator<SupplierWrite>
{
    public SupplierWriteValidator()
    {
        RuleFor(s => s.Code).NotEmpty().Matches("^[A-Za-z0-9-]{2,20}$").WithMessage("Use 2 to 20 letters, digits or hyphens, e.g. CLAAS-PL.");
        RuleFor(s => s.Name).NotEmpty().MaximumLength(200);
        RuleFor(s => s.CountryCode).NotEmpty().Matches("^[A-Za-z]{2}$").WithMessage("Use the two-letter country code, e.g. DE.");
        RuleFor(s => s.OrderEmail).MaximumLength(200).EmailAddress().When(s => !string.IsNullOrWhiteSpace(s.OrderEmail))
            .WithMessage("Use the company's order mailbox, e.g. orders@supplier.example, or leave it empty.");
        RuleFor(s => s.DefaultLeadTimeDays).InclusiveBetween((short)1, (short)365).WithMessage("The default lead time is 1 to 365 days.");
        RuleFor(s => s.CurrencyCode).NotEmpty().Matches("^[A-Za-z]{3}$").WithMessage("Use the three-letter currency code, e.g. EUR.");
    }
}

/// <summary>A contact person of a supplier: personal data (ADR 0030 decision 7).</summary>
[Description("A person to talk to at a supplier. Personal data: left out of the audit trail and of every event; can be anonymised.")]
public sealed record SupplierContactDto(
    [property: Description("Contact id.")] long Id,
    [property: Description("Supplier id.")] int SupplierId,
    [property: Description("Name; 'Anonymised Contact' after anonymisation.")] string FullName,
    [property: Description("Job title, if known.")] string? JobTitle,
    [property: Description("Business e-mail, if known.")] string? Email,
    [property: Description("Phone number, if known.")] string? Phone,
    [property: Description("Free note, if any.")] string? Note,
    [property: Description("When the personal data was erased; an anonymised contact cannot be changed.")] DateTimeOffset? AnonymisedAt,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version,
    [property: Description("True when the caller lacks Procurement.Supplier.ViewPersonalData: the name is initials (J. P.) and job title, e-mail, phone and note are hidden.")] bool Masked = false);

/// <summary>Body of adding or changing a contact person.</summary>
[Description("A contact person to add or change.")]
public sealed record SupplierContactWrite(
    [property: Description("Name, 1 to 150 characters.")] string FullName,
    [property: Description("Job title, up to 100 characters, or empty.")] string? JobTitle,
    [property: Description("Business e-mail, or empty.")] string? Email,
    [property: Description("Phone number: up to 30 digits, spaces and + ( ) - characters, or empty.")] string? Phone,
    [property: Description("Free note, up to 500 characters, or empty.")] string? Note);

public sealed class SupplierContactWriteValidator : AbstractValidator<SupplierContactWrite>
{
    public SupplierContactWriteValidator()
    {
        RuleFor(c => c.FullName).NotEmpty().MaximumLength(150);
        RuleFor(c => c.JobTitle).MaximumLength(100);
        RuleFor(c => c.Email).MaximumLength(200).EmailAddress().When(c => !string.IsNullOrWhiteSpace(c.Email))
            .WithMessage("Use an e-mail address, e.g. name@supplier.example, or leave it empty.");
        RuleFor(c => c.Phone).Matches(@"^[0-9 +()\-]{3,30}$").When(c => !string.IsNullOrWhiteSpace(c.Phone))
            .WithMessage("Use up to 30 digits, spaces and + ( ) - characters, or leave it empty.");
        RuleFor(c => c.Note).MaximumLength(500);
    }
}
