using System.Globalization;
using System.Text.RegularExpressions;

namespace SmartSpare.Web.Client.Shared;

/// <summary>
/// The one way the client writes a date (#662): "4 Feb 2027" and "4 Feb 2027, 14:05", which no reader can take for another
/// day, whatever order of day and month they are used to. Times are the browser's local time. The API and the CSV files
/// keep ISO 8601.
/// </summary>
public static partial class Dates
{
    /// <summary>The format of a day, for the date pickers too.</summary>
    public const string DayFormat = "d MMM yyyy";

    /// <summary>No-break spaces, so that a narrow column on a phone never splits a date over three lines.</summary>
    private const string ShownDayFormat = "d\u00A0MMM\u00A0yyyy";

    private const string MomentFormat = ShownDayFormat + ", HH:mm";

    /// <summary>A day and its month without the year, for the axis of a chart.</summary>
    private const string ShortFormat = "d MMM";

    public static string ToDay(this DateOnly date) => date.ToString(ShownDayFormat, CultureInfo.InvariantCulture);

    /// <summary>The local day of a moment.</summary>
    public static string ToDay(this DateTimeOffset at) => at.ToLocalTime().ToString(ShownDayFormat, CultureInfo.InvariantCulture);

    public static string ToShortDay(this DateOnly date) => date.ToString(ShortFormat, CultureInfo.InvariantCulture);

    /// <summary>The local day and time of a moment.</summary>
    public static string ToMoment(this DateTimeOffset at) => at.ToLocalTime().ToString(MomentFormat, CultureInfo.InvariantCulture);

    /// <summary>A value of a record's history as people read it: an ISO 8601 date or time in the format above, any other text as it is.</summary>
    public static string Readable(string value)
    {
        if (IsoDay().IsMatch(value) && DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            return day.ToDay();
        }

        return IsoMoment().IsMatch(value) && DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at)
            ? at.ToMoment()
            : value;
    }

    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}\z")]
    private static partial Regex IsoDay();

    // With its offset: a time without one says nothing about its zone and stays as it is.
    [GeneratedRegex(@"^\d{4}-\d{2}-\d{2}[T ]\d{2}:\d{2}(:\d{2}(\.\d+)?)?(Z|[+-]\d{2}(:?\d{2})?)\z")]
    private static partial Regex IsoMoment();
}
