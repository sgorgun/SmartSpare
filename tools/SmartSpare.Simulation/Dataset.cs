using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace SmartSpare.Simulation;

/// <summary>Units that are never added together in the primary measure (protocol, section 8).</summary>
internal enum Unit
{
    Pieces,
    Litres,
    Kilograms,
}

/// <summary>The dates of the simulation as whole weeks from the first Monday of the history (protocol, section 4).</summary>
internal static class Timeline
{
    /// <summary>Monday 4 October 2021: the first of the 104 weeks of history.</summary>
    public static readonly DateOnly HistoryStart = new(2021, 10, 4);

    public const int HistoryWeeks = 104;

    /// <summary>13 weeks from 2 October 2023, simulated and never scored.</summary>
    public const int RunInWeeks = 13;

    /// <summary>104 weeks from 1 January 2024 to 28 December 2025.</summary>
    public const int MeasuredWeeks = 104;

    public const int StartWeek = HistoryWeeks;

    public const int FirstMeasuredWeek = HistoryWeeks + RunInWeeks;

    public const int Weeks = FirstMeasuredWeek + MeasuredWeeks;

    public static DateOnly Monday(int week) => HistoryStart.AddDays(7 * week);

    public static DateOnly Date(int day) => HistoryStart.AddDays(day);

    /// <summary>The week that starts on <paramref name="monday"/>.</summary>
    public static int WeekOf(DateOnly monday) => (monday.DayNumber - HistoryStart.DayNumber) / 7;

    /// <summary>The peak months of the BA (1.1.5): February, March, July, August and September.</summary>
    public static bool IsPeak(DateOnly date) => date.Month is 2 or 3 or 7 or 8 or 9;
}

/// <summary>A hub of the network with its id as in the seed data.</summary>
internal sealed record Hub(short Id, string Code);

/// <summary>A part with its supplier's terms; the lead time is always kept.</summary>
internal sealed record SimulatedPart(
    long Id, string Brand, string Category, Unit Unit, decimal UnitCost, int LeadDays, int Moq, int PackSize);

/// <summary>A part that a hub stocks: its stock at the start and whether its demand stopped 52 weeks before the start.</summary>
internal sealed record Position(int Hub, int Part, bool Stopped, int OpeningStock);

/// <summary>One line of demand: a day counted from <see cref="Timeline.HistoryStart"/>, a position and a quantity.</summary>
internal sealed record DemandLine(int Day, int Position, int Quantity);

/// <summary>The choices of a sensitivity run that change the dataset; the primary dataset has neither.</summary>
/// <param name="UnadjustedStart">Keeps the demo's opening rule, about 8 % non-moving, instead of the adjustment to 15.5 %.</param>
/// <param name="WholePartsStop">10 % of the parts stop at every hub, instead of 10 % of the series.</param>
internal sealed record DatasetOptions(bool UnadjustedStart = false, bool WholePartsStop = false);

/// <summary>The dataset S1 of one seed (protocol, sections 4 to 6): the demand is ordered by day, then position.</summary>
internal sealed record Dataset(
    int Seed, DatasetOptions Options, IReadOnlyList<SimulatedPart> Parts, IReadOnlyList<Position> Positions, IReadOnlyList<DemandLine> Demand,
    double StockFactor)
{
    /// <summary>The SHA-256 of the whole content as text, so that a result names exactly the data it was run on.</summary>
    public string Sha256()
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Line(FormattableString text) => hash.AppendData(Encoding.UTF8.GetBytes(FormattableString.Invariant(text) + "\n"));
        foreach (var p in Parts)
        {
            Line($"part|{p.Id}|{p.Brand}|{p.Category}|{p.Unit}|{p.UnitCost.ToString("0.00", CultureInfo.InvariantCulture)}|{p.LeadDays}|{p.Moq}|{p.PackSize}");
        }

        foreach (var p in Positions)
        {
            Line($"position|{p.Hub}|{p.Part}|{(p.Stopped ? 1 : 0)}|{p.OpeningStock}");
        }

        foreach (var d in Demand)
        {
            Line($"demand|{d.Day}|{d.Position}|{d.Quantity}");
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}
