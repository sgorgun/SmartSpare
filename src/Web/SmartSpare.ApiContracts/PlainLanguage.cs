using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using FluentValidation;
using FluentValidation.Resources;

namespace SmartSpare.ApiContracts;

/// <summary>
/// The wording of the validators' default messages (#662), the same in the forms and in the API: a field is called what
/// its label says ("Order mailbox", not 'Order Email'), and the sentence is one a person would write. A rule with its own
/// <c>WithMessage</c> or <c>WithName</c> keeps it.
/// </summary>
public static class PlainLanguage
{
    /// <summary>Fields whose label is not their name in words.</summary>
    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["CountryCode"] = "Country",
        ["CurrencyCode"] = "Currency",
        ["DistanceKm"] = "Distance",
        ["Email"] = "E-mail",
        ["FullName"] = "Name",
        ["ManufactureYear"] = "Year of manufacture",
        ["MaxStock"] = "Maximum stock",
        ["Moq"] = "Minimum order quantity",
        ["OrderEmail"] = "Order mailbox",
        ["ScalingFactor"] = "Factor",
        ["TransitHours"] = "Transit",
        ["TransportCostEur"] = "Cost",
        ["WeightKg"] = "Weight",
    };

    /// <summary>The label of a member: its known label, or its name in sentence case ("SafetyStock" is "Safety stock").</summary>
    public static string Label(string member)
    {
        ArgumentNullException.ThrowIfNull(member);
        if (Labels.TryGetValue(member, out var label))
        {
            return label;
        }

        var words = new StringBuilder(member.Length + 4);
        foreach (var letter in member)
        {
            if (char.IsUpper(letter) && words.Length > 0)
            {
                words.Append(' ').Append(char.ToLowerInvariant(letter));
            }
            else
            {
                words.Append(letter);
            }
        }

        return words.ToString();
    }

    /// <summary>Runs once, before any validator of this assembly exists, in the browser and in every host.</summary>
    [ModuleInitializer]
    [SuppressMessage("Usage", "CA2255:The 'ModuleInitializer' attribute should not be used in libraries",
        Justification = "The contracts are the one assembly every host and the client load, so no composition root can forget the wording.")]
    internal static void Initialize()
    {
        ValidatorOptions.Global.LanguageManager = new Sentences();
        ValidatorOptions.Global.DisplayNameResolver = static (Type _, MemberInfo? member, LambdaExpression? _) => member is null ? null : Label(member.Name);
    }

    private sealed class Sentences : LanguageManager
    {
        public Sentences()
        {
            Culture = CultureInfo.GetCultureInfo("en");
            Add("NotEmptyValidator", "{PropertyName} is required.");
            Add("NotNullValidator", "{PropertyName} is required.");
            Add("NotEqualValidator", "{PropertyName} must not be {ComparisonValue}.");
            Add("GreaterThanValidator", "{PropertyName} must be greater than {ComparisonValue}.");
            Add("GreaterThanOrEqualValidator", "{PropertyName} must be {ComparisonValue} or more.");
            Add("LessThanValidator", "{PropertyName} must be less than {ComparisonValue}.");
            Add("LessThanOrEqualValidator", "{PropertyName} must be {ComparisonValue} or less.");
            Add("InclusiveBetweenValidator", "{PropertyName} must be between {From} and {To}. You entered {PropertyValue}.");
            Add("ExclusiveBetweenValidator", "{PropertyName} must be more than {From} and less than {To}. You entered {PropertyValue}.");
            Add("MaximumLengthValidator", "{PropertyName} must have {MaxLength} characters or fewer. You entered {TotalLength}.");
            Add("MinimumLengthValidator", "{PropertyName} must have {MinLength} characters or more. You entered {TotalLength}.");
            Add("ScalePrecisionValidator", "{PropertyName} must have at most {ExpectedPrecision} digits, {ExpectedScale} of them after the decimal point.");
            Add("EmailValidator", "{PropertyName} must be an e-mail address, for example name@company.example.");
            Add("RegularExpressionValidator", "{PropertyName} is not in the right format.");
            Add("PredicateValidator", "{PropertyName} is not valid.");
        }

        private void Add(string rule, string sentence) => AddTranslation("en", rule, sentence);
    }
}
