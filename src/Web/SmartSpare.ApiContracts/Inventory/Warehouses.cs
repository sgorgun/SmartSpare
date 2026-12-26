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

/// <summary>
/// A route a new transfer may use (STAGE_7_PLAN 4.1, PR 7n2a): the route and both of its warehouses are active, so the
/// server accepts it. The transfer form offers only these pairs.
/// </summary>
[Description("A route a new transfer may use: the route and both of its warehouses are active.")]
public sealed record TransferRouteOption(
    [property: Description("Warehouse the goods leave from.")] short FromWarehouseId,
    [property: Description("Its code, for example VLN.")] string FromCode,
    [property: Description("Its name.")] string FromName,
    [property: Description("Warehouse the goods go to.")] short ToWarehouseId,
    [property: Description("Its code, for example KLP.")] string ToCode,
    [property: Description("Its name.")] string ToName,
    [property: Description("Planned transit time in hours, consolidation included.")] decimal TransitHours);

/// <summary>A transport route between two warehouses (PR 7j2b).</summary>
[Description("A transport route from one warehouse to another, in one direction.")]
public sealed record WarehouseRouteDto(
    [property: Description("Warehouse the goods leave from.")] short FromWarehouseId,
    [property: Description("Its code, for example VLN.")] string FromCode,
    [property: Description("Warehouse the goods go to.")] short ToWarehouseId,
    [property: Description("Its code, for example KLP.")] string ToCode,
    [property: Description("Distance in km.")] decimal DistanceKm,
    [property: Description("Planned transit time in hours, consolidation included.")] decimal TransitHours,
    [property: Description("Cost of one shipment in EUR.")] decimal TransportCostEur,
    [property: Description("Archived routes stay on transfers and history but get no new transfers.")] bool IsArchived,
    [property: Description("Open transfers (proposed, approved, dispatched) between the same pair in this direction; while above 0 the route can be neither changed nor archived.")] int OpenTransfers,
    [property: Description("Concurrency version; send it back as If-Match.")] string Version);

/// <summary>Body of creating a route.</summary>
[Description("A new transport route.")]
public sealed record WarehouseRouteCreate(
    [property: Description("Warehouse the goods leave from.")] short FromWarehouseId,
    [property: Description("Warehouse the goods go to; another warehouse.")] short ToWarehouseId,
    [property: Description("Distance in km, above 0, at most one decimal.")] decimal DistanceKm,
    [property: Description("Planned transit time in hours, above 0 and at most 240, at most one decimal.")] decimal TransitHours,
    [property: Description("Cost of one shipment in EUR, 0 or more, at most two decimals.")] decimal TransportCostEur);

/// <summary>Body of changing a route; the pair never changes.</summary>
[Description("New distance, transit time and cost of a route.")]
public sealed record WarehouseRouteChange(
    [property: Description("Distance in km, above 0, at most one decimal.")] decimal DistanceKm,
    [property: Description("Planned transit time in hours, above 0 and at most 240, at most one decimal.")] decimal TransitHours,
    [property: Description("Cost of one shipment in EUR, 0 or more, at most two decimals.")] decimal TransportCostEur);

/// <summary>Rules of <see cref="WarehouseRouteChange"/>, shared by the form and the server.</summary>
public sealed class WarehouseRouteChangeValidator : AbstractValidator<WarehouseRouteChange>
{
    public WarehouseRouteChangeValidator()
    {
        RuleFor(r => r.DistanceKm).GreaterThan(0).LessThanOrEqualTo(99_999.9m).PrecisionScale(6, 1, ignoreTrailingZeros: true);
        RuleFor(r => r.TransitHours).GreaterThan(0).LessThanOrEqualTo(240).PrecisionScale(5, 1, ignoreTrailingZeros: true);
        RuleFor(r => r.TransportCostEur).GreaterThanOrEqualTo(0).LessThanOrEqualTo(99_999_999.99m).PrecisionScale(10, 2, ignoreTrailingZeros: true);
    }
}

/// <summary>Rules of <see cref="WarehouseRouteCreate"/>, shared by the form and the server.</summary>
public sealed class WarehouseRouteCreateValidator : AbstractValidator<WarehouseRouteCreate>
{
    public WarehouseRouteCreateValidator()
    {
        RuleFor(r => r.FromWarehouseId).GreaterThan((short)0).WithMessage("Choose the hub the route starts at.");
        RuleFor(r => r.ToWarehouseId).GreaterThan((short)0).WithMessage("Choose the warehouse the route goes to.")
            .NotEqual(r => r.FromWarehouseId).WithMessage("A route connects two different warehouses.");
        RuleFor(r => new WarehouseRouteChange(r.DistanceKm, r.TransitHours, r.TransportCostEur)).SetValidator(new WarehouseRouteChangeValidator()).OverridePropertyName("Route");
    }
}
