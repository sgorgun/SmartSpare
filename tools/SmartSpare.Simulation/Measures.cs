namespace SmartSpare.Simulation;

/// <summary>Units requested and served on time in one unit of measure, year and season.</summary>
internal sealed record FillCell(Unit Unit, int Year, bool Peak, long Requested, long Served);

/// <summary>
/// The stock of one year from its Sundays: the average value, the average non-moving share, the share on the last Sunday, and the
/// average share without the positions that were already non-moving at the start.
/// </summary>
internal sealed record StockYear(int Year, double AverageValueEur, double NonMovingShare, double NonMovingShareAtEnd, double NonMovingShareOfNew);

/// <summary>Orders of one year: purchases, transfers, the units transferred and their transport cost.</summary>
internal sealed record OrderYear(int Year, int Purchases, int Transfers, long PiecesTransferred, long OtherUnitsTransferred, decimal TransportCostEur);

/// <summary>The results of one run (protocol, sections 8 and 9).</summary>
internal sealed record RunMeasures(IReadOnlyList<FillCell> Fill, IReadOnlyList<StockYear> Stock, IReadOnlyList<OrderYear> Orders);

/// <summary>Collects the measures over the measured time; the run-in is never scored.</summary>
internal sealed class Measures(Dataset data, bool[] stillAtStart)
{
    private static readonly DateOnly First = Timeline.Monday(Timeline.FirstMeasuredWeek);

    private readonly Dictionary<(Unit Unit, int Year, bool Peak), (long Requested, long Served)> fill = [];
    private readonly Dictionary<int, List<(double Value, double Share, double ShareOfNew)>> sundays = [];
    private readonly Dictionary<int, OrderYear> orders = [];

    public void Demand(DateOnly date, Unit unit, int requested, int served)
    {
        if (date < First)
        {
            return;
        }

        var key = (unit, date.Year, Timeline.IsPeak(date));
        var cell = fill.GetValueOrDefault(key);
        fill[key] = (cell.Requested + requested, cell.Served + served);
    }

    public void Ordered(DateOnly date, SimulatedPart part, Order order)
    {
        ArgumentNullException.ThrowIfNull(part);
        ArgumentNullException.ThrowIfNull(order);
        if (date < First)
        {
            return;
        }

        var year = orders.GetValueOrDefault(date.Year) ?? new OrderYear(date.Year, 0, 0, 0, 0, 0);
        if (order.From is null)
        {
            orders[date.Year] = year with { Purchases = year.Purchases + 1 };
            return;
        }

        var pieces = part.Unit == Unit.Pieces ? order.Quantity : 0;
        orders[date.Year] = year with
        {
            Transfers = year.Transfers + 1,
            PiecesTransferred = year.PiecesTransferred + pieces,
            OtherUnitsTransferred = year.OtherUnitsTransferred + order.Quantity - pieces,
            TransportCostEur = year.TransportCostEur + order.CostEur,
        };
    }

    public void Sunday(DateOnly date, int[] onHand, bool[] still)
    {
        ArgumentNullException.ThrowIfNull(onHand);
        ArgumentNullException.ThrowIfNull(still);
        if (date < First)
        {
            return;
        }

        double all = 0, nonMoving = 0, allNew = 0, nonMovingNew = 0;
        for (var i = 0; i < onHand.Length; i++)
        {
            var value = onHand[i] * (double)data.Parts[data.Positions[i].Part].UnitCost;
            all += value;
            nonMoving += still[i] ? value : 0;
            if (!stillAtStart[i])
            {
                allNew += value;
                nonMovingNew += still[i] ? value : 0;
            }
        }

        if (!sundays.TryGetValue(date.Year, out var year))
        {
            sundays[date.Year] = year = [];
        }

        year.Add((all, Share(nonMoving, all), Share(nonMovingNew, allNew)));
    }

    public RunMeasures ToResult() => new(
        [.. fill.OrderBy(f => f.Key.Unit).ThenBy(f => f.Key.Year).ThenBy(f => f.Key.Peak).Select(f => new FillCell(f.Key.Unit, f.Key.Year, f.Key.Peak, f.Value.Requested, f.Value.Served))],
        [.. sundays.OrderBy(s => s.Key).Select(s => new StockYear(s.Key, s.Value.Average(v => v.Value), s.Value.Average(v => v.Share), s.Value[^1].Share, s.Value.Average(v => v.ShareOfNew)))],
        [.. orders.OrderBy(o => o.Key).Select(o => o.Value)]);

    private static double Share(double part, double whole) => whole > 0 ? part / whole : 0;
}
