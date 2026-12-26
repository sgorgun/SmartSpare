using System.ComponentModel;
using FluentValidation;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.ApiContracts.Fleet;

/// <summary>One part of a service work's standard kit.</summary>
[Description("One part of a standard kit: the part (Inventory part id, from Fleet's catalogue copy) and its quantity.")]
public sealed record ServiceWorkPartDto(
    [property: Description("Part id; an inactive part cannot be added (422 SS500).")] long PartId,
    [property: Description("Quantity, above 0 with at most three decimals.")] decimal Quantity);

/// <summary>A service work (catalogue, ADR 0025; STAGE_7_PLAN 3.5, PR 7m1).</summary>
[Description("An operation of a maintenance plan or a repair, e.g. ENG-OIL Engine oil change, with norm hours and a standard kit.")]
public sealed record ServiceWorkDto(
    [property: Description("Service work id.")] int Id,
    [property: Description("Operation code, e.g. ENG-OIL.")] string Code,
    [property: Description("Name, e.g. Engine oil and filter change.")] string Name,
    [property: Description("Norm hours of a mechanic, above 0 and at most 999.99.")] decimal NormHours,
    [property: Description("The machine model it applies to, or empty.")] int? ModelId,
    [property: Description("The brand it applies to (Inventory brand id), or empty; empty model and brand mean any machine.")] short? BrandId,
    [property: Description("The standard kit, ordered by part id.")] IReadOnlyList<ServiceWorkPartDto> Kit,
    [property: Description("Archived works stay on plans and orders but cannot be chosen.")] bool IsArchived,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version,
    [property: Description("True when the norm hours are a placeholder from the data migration of plan kits and need review; saving the work clears it (PR 7m2).")] bool NormHoursReview = false);

/// <summary>A service work of a maintenance plan or a service order.</summary>
[Description("A service work of a plan or an order: id, operation code, name and norm hours (an order keeps the norm hours of the day it was drafted).")]
public sealed record WorkLine(
    [property: Description("Service work id.")] int ServiceWorkId,
    [property: Description("Operation code, e.g. ENG-OIL.")] string Code,
    [property: Description("Name.")] string Name,
    [property: Description("Norm hours.")] decimal NormHours);

/// <summary>Body of creating or changing a service work.</summary>
[Description("A service work to create or change, with its whole standard kit.")]
public sealed record ServiceWorkWrite(
    [property: Description("Operation code: 2 to 20 capital letters, digits or hyphens, e.g. ENG-OIL. Fixed after creation except for an administrator.")] string Code,
    [property: Description("Name, up to 120 characters.")] string Name,
    [property: Description("Norm hours, above 0 and at most 999.99, at most two decimals.")] decimal NormHours,
    [property: Description("Machine model it applies to (an archived model cannot be chosen, 422 SS500), or empty.")] int? ModelId,
    [property: Description("Brand it applies to (an archived brand cannot be chosen, 422 SS500), or empty; never together with a model.")] short? BrandId,
    [property: Description("The whole standard kit (it replaces the stored one): at most 50 lines, each part once, active parts only.")] IReadOnlyList<ServiceWorkPartDto> Kit) : ICatalogWrite;

public sealed class ServiceWorkWriteValidator : AbstractValidator<ServiceWorkWrite>
{
    public ServiceWorkWriteValidator()
    {
        RuleFor(w => w.Code).NotEmpty().WithName("Operation code").Matches("^[A-Za-z0-9-]{2,20}$").WithMessage("Use 2 to 20 letters, digits or hyphens, e.g. ENG-OIL.");
        RuleFor(w => w.Name).NotEmpty().MaximumLength(120);
        RuleFor(w => w.NormHours).GreaterThan(0).LessThanOrEqualTo(999.99m).PrecisionScale(5, 2, ignoreTrailingZeros: true)
            .WithMessage("Norm hours are above 0 and at most 999.99, with at most two decimals.");
        RuleFor(w => w).Must(w => w.ModelId is null or 0 || w.BrandId is null or 0).WithName(nameof(ServiceWorkWrite.BrandId))
            .WithMessage("Choose a model or a brand, not both; leave both empty for any machine.");
        RuleFor(w => w.Kit).NotNull().Must(k => k is null || k.Count <= 50).WithMessage("A standard kit has at most 50 lines.")
            .Must(k => k is null || k.Select(l => l.PartId).Distinct().Count() == k.Count).WithMessage("A part appears only once in a kit.");
        RuleForEach(w => w.Kit).ChildRules(line =>
        {
            line.RuleFor(l => l.PartId).GreaterThan(0).WithMessage("Choose the part of every kit line.");
            line.RuleFor(l => l.Quantity).GreaterThan(0).PrecisionScale(12, 3, ignoreTrailingZeros: true)
                .WithMessage("Every kit quantity is above 0 with at most three decimals.");
        });
    }
}
