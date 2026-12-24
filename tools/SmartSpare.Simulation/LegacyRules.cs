using SmartSpare.Modules.Forecasting.Domain.Recommendations;

namespace SmartSpare.Simulation;

/// <summary>
/// The AS-IS rules (protocol, section 3): static minimum and maximum per position from a 13-week average of the served demand,
/// reviewed every Monday. At or below the minimum the order fills stock and open orders up to the maximum, with the supplier's
/// minimum order and pack size.
/// </summary>
internal sealed class LegacyRules(Dataset data, LegacySettings settings) : IReplenishmentRules
{
    public const int AverageWeeks = 13;

    private readonly int[] minimum = new int[data.Positions.Count];
    private readonly int[] maximum = new int[data.Positions.Count];
    private readonly HashSet<int> recalculations = [.. RecalculationWeeks(settings.Recalculation)];
    private bool started;

    public RuleRecord Record { get; } = new();

    public IReadOnlyList<Order> Decide(StockView stock)
    {
        ArgumentNullException.ThrowIfNull(stock);
        if (!started)
        {
            // The levels that apply at the start come from the last recalculation date before it, or on it.
            Recalculate(stock, recalculations.Where(w => w <= stock.Week).Max());
            started = true;
        }
        else if (recalculations.Contains(stock.Week))
        {
            Recalculate(stock, stock.Week);
        }

        var orders = new List<Order>();
        for (var i = 0; i < data.Positions.Count; i++)
        {
            var position = stock.OnHand[i] + stock.Incoming[i] - stock.Waiting[i];
            var needed = maximum[i] - position;
            if (position <= minimum[i] && needed > 0)
            {
                orders.Add(new Order(i, (int)RecommendationEngine.PurchaseQuantity(Suppliers.TermsOf(data.Parts[data.Positions[i].Part]), needed)));
            }
        }

        return orders;
    }

    /// <summary>The minimum and maximum of an average weekly demand, both rounded up to whole units.</summary>
    public static (int Minimum, int Maximum) Levels(double weeklyAverage, int leadDays, LegacySettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        var minimum = weeklyAverage * ((leadDays / 7.0) + settings.MinimumWeeks);
        return (RoundUp(minimum), RoundUp(minimum + (weeklyAverage * settings.MaximumWeeks)));
    }

    /// <summary>The weeks whose Monday is a recalculation date, from the year before the start on.</summary>
    public static IEnumerable<int> RecalculationWeeks(Recalculation recalculation)
    {
        if (recalculation == Recalculation.Every13Weeks)
        {
            return Enumerable.Range(0, Timeline.Weeks).Where(w => w >= Timeline.StartWeek && (w - Timeline.StartWeek) % AverageWeeks == 0);
        }

        var month = recalculation == Recalculation.April ? 4 : 1;
        return Enumerable.Range(AverageWeeks, Timeline.Weeks - AverageWeeks).Where(w => Timeline.Monday(w) is var monday && monday.Month == month && monday.Day <= 7);
    }

    private void Recalculate(StockView stock, int week)
    {
        for (var i = 0; i < data.Positions.Count; i++)
        {
            var total = 0.0;
            foreach (var quantity in stock.History(i, week - AverageWeeks, AverageWeeks))
            {
                total += quantity;
            }

            (minimum[i], maximum[i]) = Levels(total / AverageWeeks, data.Parts[data.Positions[i].Part].LeadDays, settings);
        }

        Record.Recalculations++;
    }

    /// <summary>Rounded up, without the error of the binary fraction turning a whole number into the next one.</summary>
    private static int RoundUp(double value) => (int)Math.Ceiling(value - 1e-9);
}
