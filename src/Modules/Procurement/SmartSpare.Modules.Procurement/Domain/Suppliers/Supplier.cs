using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// A supplier (<c>procurement.supplier</c>, STAGE_7_PLAN 3.4, PR 7k2) on the shared master-data mechanism: code, name,
/// country, the shared order mailbox, the default lead time and the default currency of its prices (ADR 0030). Its
/// contact persons are personal data and live in <see cref="SupplierContact"/>. Editing defaults to the Administrator
/// only (ADR 0028, separation of duties from purchase-order creation).
/// </summary>
internal sealed partial class Supplier : MasterRecord<int>
{
    public const short MaxLeadTimeDays = 365;

    public static readonly Error InvalidCode = Error.Validation("Procurement.InvalidSupplierCode", "A supplier code has 2 to 20 capital letters, digits or hyphens, e.g. CLAAS-PL.");

    public static readonly Error InvalidCountry = Error.Validation("Procurement.InvalidSupplierCountry", "The country is an ISO 3166-1 alpha-2 code, e.g. DE.");

    public static readonly Error InvalidEmail = Error.Validation("Procurement.InvalidOrderEmail", "The order mailbox is an e-mail address, e.g. orders@supplier.example.");

    public static readonly Error InvalidLeadTime = Error.Validation("Procurement.InvalidLeadTime", "The default lead time is 1 to 365 days.");

    public static readonly Error InvalidCurrency = Error.Validation("Procurement.InvalidCurrency", "The currency is an ISO 4217 code, e.g. EUR.");

    private Supplier()
    {
        CountryCode = null!;
        CurrencyCode = null!;
    }

    private Supplier(string code, string name, SupplierTerms terms)
        : base(code, name)
    {
        CountryCode = terms.CountryCode;
        CurrencyCode = terms.CurrencyCode;
        Apply(terms);
    }

    public string CountryCode { get; private set; }

    /// <summary>The shared order mailbox of the company, not a person (ADR 0030 decision 7).</summary>
    public string? OrderEmail { get; private set; }

    public short DefaultLeadTimeDays { get; private set; }

    /// <summary>ISO 4217 default currency of the supplier's prices; <c>ref.currency</c> checks it in the database.</summary>
    public string CurrencyCode { get; private set; }

    public static Result<string> NormaliseCode(string? code) => MasterRecordRules.NormaliseCode(code, CodePattern(), InvalidCode);

    public static Result<Supplier> Create(string? code, string? name, SupplierTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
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

        var checkedTerms = Check(terms);
        return checkedTerms.IsFailure ? checkedTerms.Error : new Supplier(normalisedCode.Value, normalisedName.Value, checkedTerms.Value);
    }

    /// <summary>Changes everything but the code; <see langword="true"/> if anything changed.</summary>
    public Result<bool> Update(string? name, SupplierTerms terms)
    {
        ArgumentNullException.ThrowIfNull(terms);
        var checkedTerms = Check(terms);
        if (checkedTerms.IsFailure)
        {
            return checkedTerms.Error;
        }

        var renamed = Rename(name);
        if (renamed.IsFailure)
        {
            return renamed.Error;
        }

        var next = checkedTerms.Value;
        var changed = renamed.Value || CountryCode != next.CountryCode || OrderEmail != next.OrderEmail
                      || DefaultLeadTimeDays != next.DefaultLeadTimeDays || CurrencyCode != next.CurrencyCode;
        Apply(next);
        return changed;
    }

    private static Result<SupplierTerms> Check(SupplierTerms terms)
    {
        var country = terms.CountryCode?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!CountryPattern().IsMatch(country))
        {
            return InvalidCountry;
        }

        var email = string.IsNullOrWhiteSpace(terms.OrderEmail) ? null : terms.OrderEmail.Trim();
        if (email is not null && (email.Length > 200 || !EmailPattern().IsMatch(email)))
        {
            return InvalidEmail;
        }

        if (terms.DefaultLeadTimeDays is < 1 or > MaxLeadTimeDays)
        {
            return InvalidLeadTime;
        }

        var currency = terms.CurrencyCode?.Trim().ToUpperInvariant() ?? string.Empty;
        return CurrencyPattern().IsMatch(currency)
            ? terms with { CountryCode = country, OrderEmail = email, CurrencyCode = currency }
            : InvalidCurrency;
    }

    private void Apply(SupplierTerms terms)
    {
        CountryCode = terms.CountryCode;
        OrderEmail = terms.OrderEmail;
        DefaultLeadTimeDays = terms.DefaultLeadTimeDays;
        CurrencyCode = terms.CurrencyCode;
    }

    [GeneratedRegex("^[A-Z0-9-]{2,20}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodePattern();

    [GeneratedRegex("^[A-Z]{2}$", RegexOptions.CultureInvariant)]
    private static partial Regex CountryPattern();

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyPattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$", RegexOptions.CultureInvariant)]
    private static partial Regex EmailPattern();
}

/// <summary>Everything of a supplier but its code and name.</summary>
internal sealed record SupplierTerms(string CountryCode, string? OrderEmail, short DefaultLeadTimeDays, string CurrencyCode);
