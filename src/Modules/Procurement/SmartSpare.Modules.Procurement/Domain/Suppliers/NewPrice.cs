using System.Text.RegularExpressions;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// A price about to join a part supplier's append-only history (ADR 0030 decision 1). It starts today or later, so the
/// price of a past day never changes; it is never edited afterwards, only withdrawn while it has not started.
/// </summary>
internal sealed partial record NewPrice(DateOnly ValidFrom, decimal UnitPrice, string CurrencyCode)
{
    public static readonly Error StartsInThePast = Error.BusinessRule("SS503", "A price starts today or later; the price of a past day never changes.");

    public static readonly Error InvalidPrice = Error.Validation("Procurement.InvalidPrice", "The unit price is positive with at most 2 decimals.");

    public static readonly Error InvalidCurrency = Error.Validation("Procurement.InvalidCurrency", "The currency is an ISO 4217 code, e.g. EUR.");

    public static readonly Error NotWithdrawable = Error.BusinessRule("SS503", "Only a price that has not started yet can be withdrawn; enter a new price instead.");

    public static Result<NewPrice> Create(DateOnly validFrom, DateOnly today, decimal unitPrice, string? currencyCode, string supplierCurrency)
    {
        if (validFrom < today)
        {
            return StartsInThePast;
        }

        if (unitPrice <= 0 || decimal.Round(unitPrice, 2) != unitPrice || unitPrice >= 10_000_000_000m)
        {
            return InvalidPrice;
        }

        var currency = (string.IsNullOrWhiteSpace(currencyCode) ? supplierCurrency : currencyCode).Trim().ToUpperInvariant();
        return CurrencyPattern().IsMatch(currency) ? new NewPrice(validFrom, unitPrice, currency) : InvalidCurrency;
    }

    /// <summary>past, current or future for a price starting on <paramref name="validFrom"/>, given the start of the price in effect today.</summary>
    public static string StateOf(DateOnly validFrom, DateOnly today, DateOnly? currentStart)
    {
        if (validFrom > today)
        {
            return "future";
        }

        return validFrom == currentStart ? "current" : "past";
    }

    [GeneratedRegex("^[A-Z]{3}$", RegexOptions.CultureInvariant)]
    private static partial Regex CurrencyPattern();
}
