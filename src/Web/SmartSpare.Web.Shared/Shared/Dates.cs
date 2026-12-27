using System.Globalization;

namespace SmartSpare.Web.Client.Shared;

/// <summary>
/// The one way the client writes a date (#662): "4 Feb 2027" and "4 Feb 2027, 14:05", which no reader can take for another
/// day, whatever order of day and month they are used to. Times are the browser's local time. The API and the CSV files
/// keep ISO 8601.
/// </summary>
public static class Dates
{
    /// <summary>The format of a day, for the date pickers too.</summary>
    public const string DayFormat = "d MMM yyyy";

    private const string MomentFormat = "d MMM yyyy, HH:mm";

    /// <summary>A day and its month without the year, for the axis of a chart.</summary>
    private const string ShortFormat = "d MMM";

    public static string ToDay(this DateOnly date) => date.ToString(DayFormat, CultureInfo.InvariantCulture);

    /// <summary>The local day of a moment.</summary>
    public static string ToDay(this DateTimeOffset at) => at.ToLocalTime().ToString(DayFormat, CultureInfo.InvariantCulture);

    public static string ToShortDay(this DateOnly date) => date.ToString(ShortFormat, CultureInfo.InvariantCulture);

    /// <summary>The local day and time of a moment.</summary>
    public static string ToMoment(this DateTimeOffset at) => at.ToLocalTime().ToString(MomentFormat, CultureInfo.InvariantCulture);
}
