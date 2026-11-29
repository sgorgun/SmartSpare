using System.ComponentModel;
using FluentValidation;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.ApiContracts.Fleet;

/// <summary>The kinds of customer (STAGE_7_PLAN 3.5).</summary>
public static class CustomerKinds
{
    public const string Company = "company";

    public const string Individual = "individual";

    public static IReadOnlyList<string> All { get; } = [Company, Individual];
}

/// <summary>A customer of the dealer (catalogue, ADR 0025; personal data, STAGE_7_PLAN 14.5).</summary>
[Description("A machine owner: a farm company or a private farmer. A private farmer's name is personal data, masked without Fleet.Customer.ViewPersonalData; a company's name is not.")]
public sealed record CustomerDto(
    [property: Description("Customer id.")] long Id,
    [property: Description("Pseudonymous business key, e.g. CUST-000007.")] string Code,
    [property: Description("Name; a private farmer's is masked to code and initials (e.g. 'CUST-000142 · J. P.') when NameMasked is true, 'Anonymised Customer' after anonymisation.")] string Name,
    [property: Description("True when the caller lacks Fleet.Customer.ViewPersonalData and Name is masked.")] bool NameMasked,
    [property: Description("company or individual.")] string Kind,
    [property: Description("Regional hub that serves the customer (Inventory warehouse id).")] short RegionWarehouseId,
    [property: Description("Farm size in hectares, if known.")] decimal? FarmSizeHa,
    [property: Description("When the personal data was erased; an anonymised customer cannot be changed.")] DateTimeOffset? AnonymisedAt,
    [property: Description("Archived customers stay on machines and history but cannot be chosen.")] bool IsArchived,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of creating or changing a customer.</summary>
[Description("A customer to create or change. Needs Fleet.Customer.ViewPersonalData, because the name is personal data.")]
public sealed record CustomerWrite(
    [property: Description("Business key CUST-NNNNNN, e.g. CUST-000007. Never changes after creation.")] string Code,
    [property: Description("Name of the farm or the farmer, up to 200 characters.")] string Name,
    [property: Description("company or individual.")] string Kind,
    [property: Description("Regional hub (Inventory warehouse id); an archived hub cannot be chosen (422 SS500).")] short RegionWarehouseId,
    [property: Description("Farm size in hectares (0.1 to 9,999,999.9), or empty.")] decimal? FarmSizeHa) : ICatalogWrite;

public sealed class CustomerWriteValidator : AbstractValidator<CustomerWrite>
{
    public CustomerWriteValidator()
    {
        RuleFor(c => c.Code).NotEmpty().Matches("^[Cc][Uu][Ss][Tt]-[0-9]{6}$").WithMessage("Use CUST- and six digits, e.g. CUST-000007.");
        RuleFor(c => c.Name).NotEmpty().MaximumLength(200);
        RuleFor(c => c.Kind).Must(k => CustomerKinds.All.Contains(k)).WithMessage("Choose company or individual.");
        RuleFor(c => c.RegionWarehouseId).GreaterThan((short)0).WithMessage("Choose the regional hub.");
        RuleFor(c => c.FarmSizeHa).InclusiveBetween(0.1m, 9_999_999.9m).When(c => c.FarmSizeHa is not null)
            .WithMessage("The farm size is 0.1 to 9,999,999.9 hectares, or empty.");
    }
}
