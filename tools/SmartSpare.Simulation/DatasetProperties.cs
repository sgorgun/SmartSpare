using System.Globalization;

namespace SmartSpare.Simulation;

/// <summary>
/// The properties of a dataset that the protocol compares with the BA (section 5), calculated from the generated data only: no
/// stock is simulated and no fill rate is known. Year 1 is 2024.
/// </summary>
internal sealed record DatasetProperties(
    int Seed, string Sha256, int Series, double StoppedSeries, double PeakTurnover, double LeadDaysMean, int LeadDaysMin, int LeadDaysMax,
    double LeadUnder30Days, double ZeroWeeks, double UnadjustedStockMillion, double UnadjustedNonMoving, double StockFactor, double StockMillion,
    double NonMoving, double SellsElsewhere, double LitresOfUnits, double LitresOfTurnover)
{
    public static readonly IReadOnlyList<string> Columns =
    [
        "seed", "sha256", "series", "stopped_series", "peak_turnover", "lead_days_mean", "lead_days_min", "lead_days_max", "lead_under_30_days",
        "zero_weeks", "unadjusted_stock_meur", "unadjusted_non_moving", "stock_factor", "stock_meur", "non_moving", "sells_elsewhere",
        "litres_of_units", "litres_of_turnover",
    ];

    public static DatasetProperties Of(Dataset dataset, Dataset unadjusted)
    {
        ArgumentNullException.ThrowIfNull(dataset);
        ArgumentNullException.ThrowIfNull(unadjusted);
        var (parts, positions) = (dataset.Parts, dataset.Positions);
        double turnover = 0, peak = 0, litres = 0, units = 0, litreTurnover = 0;
        var weeksWithDemand = new int[positions.Count];
        var movedBeforeStart = new bool[positions.Count];
        foreach (var line in dataset.Demand)
        {
            var part = parts[positions[line.Position].Part];
            weeksWithDemand[line.Position]++;
            movedBeforeStart[line.Position] |= line.Day >= 7 * (Timeline.StartWeek - DatasetGenerator.StoppedWeeks) && line.Day < 7 * Timeline.StartWeek;
            var date = Timeline.Date(line.Day);
            if (date.Year != 2024)
            {
                continue;
            }

            var value = line.Quantity * (double)part.UnitCost;
            turnover += value;
            units += line.Quantity;
            peak += Timeline.IsPeak(date) ? value : 0;
            litres += part.Unit == Unit.Litres ? line.Quantity : 0;
            litreTurnover += part.Unit == Unit.Litres ? value : 0;
        }

        var selling = Enumerable.Range(0, positions.Count).Where(i => !positions[i].Stopped).ToList();
        var partsSoldSomewhere = Enumerable.Range(0, positions.Count).Where(i => movedBeforeStart[i]).Select(i => positions[i].Part).ToHashSet();
        double Value(Dataset d, Func<int, bool> of) =>
            Enumerable.Range(0, positions.Count).Where(of).Sum(i => d.Positions[i].OpeningStock * (double)parts[positions[i].Part].UnitCost);
        var still = Value(dataset, i => !movedBeforeStart[i]);
        return new DatasetProperties(dataset.Seed, dataset.Sha256(), positions.Count, positions.Count(p => p.Stopped) / (double)positions.Count,
            peak / turnover, parts.Average(p => p.LeadDays), parts.Min(p => p.LeadDays), parts.Max(p => p.LeadDays),
            parts.Count(p => p.LeadDays < 30) / (double)parts.Count, selling.Average(i => 1 - (weeksWithDemand[i] / (double)Timeline.Weeks)),
            Value(unadjusted, _ => true) / 1e6, Value(unadjusted, i => !movedBeforeStart[i]) / Value(unadjusted, _ => true), dataset.StockFactor,
            Value(dataset, _ => true) / 1e6, still / Value(dataset, _ => true),
            Value(dataset, i => !movedBeforeStart[i] && partsSoldSomewhere.Contains(positions[i].Part)) / still, litres / units, litreTurnover / turnover);
    }

    public string ToCsv()
    {
        static string F(double value) => value.ToString("0.0000", CultureInfo.InvariantCulture);
        return string.Join(',', Seed.ToString(CultureInfo.InvariantCulture), Sha256, Series.ToString(CultureInfo.InvariantCulture), F(StoppedSeries), F(PeakTurnover),
            F(LeadDaysMean), LeadDaysMin.ToString(CultureInfo.InvariantCulture), LeadDaysMax.ToString(CultureInfo.InvariantCulture), F(LeadUnder30Days),
            F(ZeroWeeks), F(UnadjustedStockMillion), F(UnadjustedNonMoving), F(StockFactor), F(StockMillion), F(NonMoving), F(SellsElsewhere),
            F(LitresOfUnits), F(LitresOfTurnover));
    }
}
