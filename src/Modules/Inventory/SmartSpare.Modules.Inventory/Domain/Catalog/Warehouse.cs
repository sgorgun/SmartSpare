using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory.Domain.Catalog;

/// <summary>
/// A warehouse of the dealer network (<c>inventory.warehouse</c>, STAGE_7_PLAN 3.1, PR 7j2). Its code is fixed for
/// everyone, administrators included, because CSV files, the demo data and reports refer to hubs by code (product owner,
/// 28 November 2026; plan 14.3 item 9). Stock, transfers, kit holds, routes and responsibles refer to it by id; Fleet and
/// Identity keep read-only copies fed by <c>WarehouseCatalogChanged</c> (ADR 0029).
/// </summary>
internal sealed partial class Warehouse : MasterRecord<short>
{
    public const int MaxNameLength = 120;

    public const int MaxCityLength = 80;

    public const int MaxAddressLength = 200;

    public static readonly Error InvalidCode = Error.Validation("Inventory.InvalidWarehouseCode", "A warehouse code has 3 to 10 capital letters, e.g. KLP.");

    public static readonly Error InvalidCity = Error.Validation("Inventory.InvalidWarehouseCity", $"The city has 1 to {MaxCityLength} characters.");

    public static readonly Error AddressTooLong = Error.Validation("Inventory.WarehouseAddressTooLong", $"The address has at most {MaxAddressLength} characters.");

    public static readonly Error InvalidCoordinates = Error.Validation(
        "Inventory.InvalidWarehouseCoordinates", "Give both coordinates or none: latitude from -90 to 90 and longitude from -180 to 180, at most five decimals.");

    private Warehouse()
    {
        City = null!;
    }

    private Warehouse(string code, string name, WarehouseDetails details)
        : base(code, name)
    {
        City = details.City;
        Apply(details);
    }

    public string City { get; private set; }

    public string? Address { get; private set; }

    /// <summary>The one central hub of the network (a partial unique index allows only one).</summary>
    public bool IsCentralHub { get; private set; }

    public decimal? Latitude { get; private set; }

    public decimal? Longitude { get; private set; }

    public static Result<string> NormaliseCode(string? code) => MasterRecordRules.NormaliseCode(code, CodePattern(), InvalidCode);

    public static Result<Warehouse> Create(string? code, string? name, WarehouseDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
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

        var checkedDetails = Check(details);
        return checkedDetails.IsFailure ? checkedDetails.Error : new Warehouse(normalisedCode.Value, normalisedName.Value, checkedDetails.Value);
    }

    /// <summary>Changes everything but the code; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Update(string? name, WarehouseDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);
        var checkedDetails = Check(details);
        if (checkedDetails.IsFailure)
        {
            return checkedDetails.Error;
        }

        var renamed = Rename(name, MaxNameLength);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var next = checkedDetails.Value;
        var changed = renamed.Value || City != next.City || Address != next.Address || IsCentralHub != next.IsCentralHub
                      || Latitude != next.Latitude || Longitude != next.Longitude;
        Apply(next);
        return changed;
    }

    private static Result<WarehouseDetails> Check(WarehouseDetails details)
    {
        var city = details.City?.Trim() ?? string.Empty;
        if (city.Length is 0 or > MaxCityLength)
        {
            return InvalidCity;
        }

        var address = string.IsNullOrWhiteSpace(details.Address) ? null : details.Address.Trim();
        if (address is { Length: > MaxAddressLength })
        {
            return AddressTooLong;
        }

        if (details.Latitude is null != details.Longitude is null
            || details.Latitude is < -90 or > 90 || details.Longitude is < -180 or > 180
            || (details.Latitude is { } lat && decimal.Round(lat, 5) != lat) || (details.Longitude is { } lon && decimal.Round(lon, 5) != lon))
        {
            return InvalidCoordinates;
        }

        return details with { City = city, Address = address };
    }

    private void Apply(WarehouseDetails details)
    {
        City = details.City;
        Address = details.Address;
        IsCentralHub = details.IsCentralHub;
        Latitude = details.Latitude;
        Longitude = details.Longitude;
    }

    [GeneratedRegex("^[A-Z]{3,10}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}

/// <summary>Everything of a warehouse but its code and name.</summary>
internal sealed record WarehouseDetails(string City, string? Address, bool IsCentralHub, decimal? Latitude, decimal? Longitude);
