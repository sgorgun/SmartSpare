using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Inventory;

/// <summary>A warehouse of the dealer network (Inventory's catalogue since PR 7j2, ADR 0025).</summary>
[Description("A warehouse of the dealer network.")]
public sealed record WarehouseDto(
    [property: Description("Warehouse id; the same id in every module's copy.")] short Id,
    [property: Description("Business key, for example KLP; fixed for everyone after creation.")] string Code,
    [property: Description("Display name, up to 120 characters.")] string Name,
    [property: Description("City.")] string City,
    [property: Description("Street address, if known.")] string? Address,
    [property: Description("True for the one central hub.")] bool IsCentralHub,
    [property: Description("Latitude, WGS 84.")] decimal? Latitude,
    [property: Description("Longitude, WGS 84.")] decimal? Longitude,
    [property: Description("Archived warehouses stay on documents and history but get no new stock, transfers, orders or assignments.")] bool IsArchived,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version)
{
    /// <summary>Not archived: offered in pickers.</summary>
    [Description("True unless archived; only active warehouses are offered in pickers.")]
    public bool IsActive => !IsArchived;
}

/// <summary>Body of creating or changing a warehouse.</summary>
[Description("A warehouse to create or change.")]
public sealed record WarehouseWrite(
    [property: Description("Business key: 3 to 10 capital letters. Fixed after creation, for administrators too: files, the demo data and reports refer to hubs by code.")] string Code,
    [property: Description("Display name, up to 120 characters.")] string Name,
    [property: Description("City, up to 80 characters.")] string City,
    [property: Description("Street address, up to 200 characters; empty for none.")] string? Address,
    [property: Description("True for the one central hub; only one warehouse may be central.")] bool IsCentralHub,
    [property: Description("Latitude from -90 to 90, at most five decimals; give both coordinates or none.")] decimal? Latitude,
    [property: Description("Longitude from -180 to 180, at most five decimals.")] decimal? Longitude) : MasterData.ICatalogWrite;

/// <summary>Rules of <see cref="WarehouseWrite"/>, shared by the form and the server.</summary>
public sealed class WarehouseWriteValidator : AbstractValidator<WarehouseWrite>
{
    public WarehouseWriteValidator()
    {
        RuleFor(w => w.Code).NotEmpty().Matches("^[A-Za-z]{3,10}$").WithMessage("Use 3 to 10 letters, e.g. KLP.");
        RuleFor(w => w.Name).NotEmpty().MaximumLength(120);
        RuleFor(w => w.City).NotEmpty().MaximumLength(80);
        RuleFor(w => w.Address).MaximumLength(200);
        RuleFor(w => w.Latitude).InclusiveBetween(-90, 90).When(w => w.Latitude is not null);
        RuleFor(w => w.Longitude).InclusiveBetween(-180, 180).When(w => w.Longitude is not null);
        RuleFor(w => w).Must(w => w.Latitude is null == w.Longitude is null).WithName("Coordinates").WithMessage("Give both coordinates or none.");
    }
}
