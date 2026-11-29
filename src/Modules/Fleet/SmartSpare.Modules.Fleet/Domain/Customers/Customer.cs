using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.Customers;

/// <summary>Whether a customer is a farm company or a private farmer (<c>fleet.customer.kind</c>).</summary>
internal enum CustomerKind
{
    Company,
    Individual,
}

/// <summary>
/// A machine owner (<c>fleet.customer</c>, STAGE_7_PLAN 3.5, PR 7l1b) on the shared master-data mechanism: the
/// pseudonymous code <c>CUST-NNNNNN</c>, which never changes, the name, the kind, the regional hub and the farm size.
/// Many farmers are private persons, so the name is personal data (plan 14.5): it is masked for callers without the
/// permission to see it (<see cref="CustomerName.Mask"/>), left out of the audit trail and of every event, and erased by
/// <c>fleet.anonymise_customer</c>. An anonymised customer is never changed again; the database refuses it too (SS503).
/// </summary>
internal sealed partial class Customer : MasterRecord<long>
{
    /// <summary>The name an anonymised customer keeps (<c>fleet.anonymise_customer</c>).</summary>
    public const string AnonymisedName = "Anonymised Customer";

    /// <summary>Upper bound of <c>numeric(8,1)</c>.</summary>
    public const decimal MaxFarmSizeHa = 9_999_999.9m;

    public static readonly Error InvalidCode = Error.Validation("Fleet.InvalidCustomerCode", "A customer code is CUST- and six digits, e.g. CUST-000007.");

    public static readonly Error InvalidKind = Error.Validation("Fleet.InvalidCustomerKind", "A customer is a company or an individual.");

    public static readonly Error InvalidRegion = Error.Validation("Fleet.InvalidCustomerRegion", "Choose the regional hub that serves the customer.");

    public static readonly Error InvalidFarmSize = Error.Validation("Fleet.InvalidFarmSize", "The farm size is 0.1 to 9,999,999.9 hectares, or empty.");

    public static readonly Error Anonymised = Error.BusinessRule("Fleet.CustomerAnonymised", "The customer was anonymised and cannot be changed.");

    private Customer()
    {
    }

    private Customer(string code, string name, CustomerProfile profile)
        : base(code, name) => Apply(profile);

    public CustomerKind Kind { get; private set; }

    /// <summary>Inventory warehouse id of the regional hub; Fleet's warehouse copy names it (ADR 0029).</summary>
    public short RegionWarehouseId { get; private set; }

    public decimal? FarmSizeHa { get; private set; }

    /// <summary>HMAC of the ERP customer id (<c>util.pseudonymise</c>), set by data loads only; erased by anonymisation.</summary>
    public byte[]? ErpRefHash { get; private set; }

    /// <summary>When the personal data was erased; set only by <c>fleet.anonymise_customer</c>.</summary>
    public DateTimeOffset? AnonymisedAt { get; private set; }

    public static Result<string> NormaliseCode(string? code) => MasterRecordRules.NormaliseCode(code, CodePattern(), InvalidCode);

    public static Result<CustomerKind> ParseKind(string? kind) => kind?.Trim().ToLowerInvariant() switch
    {
        "company" => CustomerKind.Company,
        "individual" => CustomerKind.Individual,
        _ => InvalidKind,
    };

    public static Result<Customer> Create(string? code, string? name, CustomerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        var normalisedCode = NormaliseCode(code);
        if (normalisedCode.IsFailure)
        {
            return normalisedCode.Error;
        }

        var normalisedName = MasterRecordRules.NormaliseName(name);
        if (normalisedName.IsFailure)
        {
            return normalisedName.Error;
        }

        var checkedProfile = Check(profile);
        return checkedProfile.IsFailure ? checkedProfile.Error : new Customer(normalisedCode.Value, normalisedName.Value, checkedProfile.Value);
    }

    /// <summary>Changes everything but the code; <see langword="true"/> if anything changed. An anonymised customer is never changed.</summary>
    public Result<bool> Update(string? name, CustomerProfile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        if (AnonymisedAt is not null)
        {
            return Anonymised;
        }

        var checkedProfile = Check(profile);
        if (checkedProfile.IsFailure)
        {
            return checkedProfile.Error;
        }

        var renamed = Rename(name);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var next = checkedProfile.Value;
        var changed = renamed.Value || Kind != next.Kind || RegionWarehouseId != next.RegionWarehouseId || FarmSizeHa != next.FarmSizeHa;
        Apply(next);
        return changed;
    }

    private static Result<CustomerProfile> Check(CustomerProfile profile)
    {
        if (!Enum.IsDefined(profile.Kind))
        {
            return InvalidKind;
        }

        if (profile.RegionWarehouseId <= 0)
        {
            return InvalidRegion;
        }

        if (profile.FarmSizeHa is { } size && (size < 0.1m || size > MaxFarmSizeHa || decimal.Round(size, 1) != size))
        {
            return InvalidFarmSize;
        }

        return profile;
    }

    private void Apply(CustomerProfile profile)
    {
        Kind = profile.Kind;
        RegionWarehouseId = profile.RegionWarehouseId;
        FarmSizeHa = profile.FarmSizeHa;
    }

    [GeneratedRegex(@"^CUST-\d{6}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();
}

/// <summary>Everything of a customer but its code and name.</summary>
internal sealed record CustomerProfile(CustomerKind Kind, short RegionWarehouseId, decimal? FarmSizeHa);

/// <summary>
/// How a customer's name is shown to a caller without the permission to see personal data (plan 14.5): the same rule as
/// <c>util.mask_name</c> in the database, so the API and <c>fleet.v_customer</c> agree. The first word keeps its initial
/// and a full stop, every further word its initial and three asterisks: "Jonas Petraitis" → "J. P***".
/// </summary>
internal static class CustomerName
{
    public static string Mask(string? name)
    {
        var words = (name ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return string.Join(' ', words.Select((word, i) => Initial(word) + (i == 0 ? "." : "***")));
    }

    /// <summary>The first character, a whole code point as <c>left(word, 1)</c> takes it.</summary>
    private static string Initial(string word) => char.ConvertFromUtf32(char.ConvertToUtf32(word, 0));
}
