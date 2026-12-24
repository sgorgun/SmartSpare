using System.Globalization;

namespace SmartSpare.Simulation;

/// <summary>
/// Generates S1 (protocol, sections 4 to 6) by the rules of <c>db/testdata/T001__demo_dataset.sql</c>, sections 3 to 6: the parts
/// and their supplier's terms, which hub stocks them, the demand model of every series with the seasonal showcase parts, and the
/// opening stock. The named parts of the demo story are left out.
/// </summary>
internal static class DatasetGenerator
{
    public const int DefaultParts = 2000;

    /// <summary>The non-moving share of the stock value at the start: the middle of the BA's 14 to 17 %.</summary>
    public const double TargetNonMovingShare = 0.155;

    /// <summary>The weeks before the start in which a stopped series has no demand and a non-moving position is recognised.</summary>
    public const int StoppedWeeks = 52;

    private static readonly string[] Brands = ["CLAAS", "CLAAS", "JD", "JD", "JD", "FENDT", "MF", "MF", "LEMKEN", "VAD", "CASE", "NH"];

    private static readonly Dictionary<string, int> SupplierLeadDays = new()
    {
        ["CLAAS"] = 28,
        ["JD"] = 35,
        ["FENDT"] = 30,
        ["MF"] = 30,
        ["LEMKEN"] = 21,
        ["VAD"] = 21,
        ["CASE"] = 42,
        ["NH"] = 42,
    };

    /// <summary>The ISO weeks of a showcase part's peak, by category.</summary>
    private static readonly Dictionary<string, (int From, int To)> PeakWeeks = new()
    {
        ["BELTS"] = (1, 9),
        ["BEARINGS"] = (1, 9),
        ["SEALS"] = (1, 9),
        ["TINES"] = (10, 19),
        ["COULTERS"] = (10, 19),
        ["METERING"] = (10, 19),
        ["CHOPPER_BLADES"] = (26, 35),
        ["KNIVES"] = (26, 35),
        ["RASP_BARS"] = (26, 35),
        ["SHARES"] = (36, 44),
        ["DISCS"] = (36, 44),
    };

    private static readonly int[] IsoWeeks = [.. Enumerable.Range(0, Timeline.Weeks).Select(w => ISOWeek.GetWeekOfYear(Timeline.Monday(w).ToDateTime(TimeOnly.MinValue)))];

    public static Dataset Generate(int seed, DatasetOptions options, int partCount = DefaultParts)
    {
        ArgumentNullException.ThrowIfNull(options);
        var parts = Enumerable.Range(1, partCount).Select(id => Part(seed, id)).ToList();
        var positions = new List<Position>();
        var demand = new List<DemandLine>();
        var moving = new List<bool>();
        for (var hub = 0; hub < Network.Hubs.Count; hub++)
        {
            for (var part = 0; part < parts.Count; part++)
            {
                var model = Series(seed, hub, parts[part], options);
                if (!model.Stocked)
                {
                    continue;
                }

                var lines = Demand(seed, hub, parts[part], model, positions.Count);
                moving.Add(lines.Exists(d => d.Day >= 7 * (Timeline.StartWeek - StoppedWeeks) && d.Day < 7 * Timeline.StartWeek));
                positions.Add(new Position(hub, part, model.Stopped, Opening(seed, hub, parts[part], model)));
                demand.AddRange(lines);
            }
        }

        var factor = options.UnadjustedStart ? 1 : StockFactor(parts, positions, moving);
        if (!options.UnadjustedStart)
        {
            positions = [.. positions.Select((p, i) => moving[i] ? p : p with { OpeningStock = Adjust(p.OpeningStock, factor, parts[p.Part].Unit) })];
        }

        return new Dataset(seed, options, parts, positions, [.. demand.OrderBy(d => d.Day).ThenBy(d => d.Position)], factor);
    }

    private static SimulatedPart Part(int seed, int id)
    {
        var random = new RandomStream(seed, StreamPurpose.Part, 0, id);
        var brand = Brands[random.Next(Brands.Length)];
        var category = Network.Categories[random.Next(Network.Categories.Count)];
        var costDraw = random.Next();
        var unit = category switch
        {
            "ENGINE_OIL" or "TRANS_OIL" => Unit.Litres,
            "GREASE" => Unit.Kilograms,
            _ => Unit.Pieces,
        };
        var cost = Math.Round((decimal)(unit == Unit.Litres ? 3.5 + (costDraw * 5) : Math.Exp(Math.Log(8) + (costDraw * Math.Log(80)))), 2, MidpointRounding.AwayFromZero);
        var (moq, pack) = Terms(unit, cost);
        return new SimulatedPart(id, brand, category, unit, cost, SupplierLeadDays[brand] + (id % 15), moq, pack);
    }

    private static (int Moq, int Pack) Terms(Unit unit, decimal cost)
    {
        if (unit == Unit.Litres)
        {
            return (20, 20);
        }

        return cost switch
        {
            < 20 => (10, 5),
            < 60 => (2, 2),
            _ => (1, 1),
        };
    }

    private static SeriesModel Series(int seed, int hub, SimulatedPart part, DatasetOptions options)
    {
        var random = new RandomStream(seed, StreamPurpose.Series, hub, part.Id);
        var (stockedDraw, rateDraw, sizeDraw, stopDraw) = (random.Next(), random.Next(), random.Next(), random.Next());
        var stocked = Network.Hubs[hub].Code == "VLN" || stockedDraw < 0.45;
        var stopped = options.WholePartsStop ? new RandomStream(seed, StreamPurpose.PartStop, 0, part.Id).Next() < 0.10 : stopDraw < 0.10;
        if (part.Id % 8 == 0 && part.Unit != Unit.Litres && PeakWeeks.TryGetValue(part.Category, out var peak))
        {
            return new SeriesModel(stocked, 0.5 + (part.Id % 5 * 0.25), 1.5 + (part.Id % 3 * 0.5), false, peak.From, peak.To, 3 + (int)(part.Id / 8 % 3));
        }

        return new SeriesModel(stocked, 0.01 + (1.2 * Math.Pow(rateDraw, 3)), 0.3 + (2.5 * sizeDraw), stopped, 0, 0, 1);
    }

    private static List<DemandLine> Demand(int seed, int hub, SimulatedPart part, SeriesModel model, int position)
    {
        var random = new RandomStream(seed, StreamPurpose.Demand, hub, part.Id);
        var lines = new List<DemandLine>();
        for (var week = 0; week < Timeline.Weeks; week++)
        {
            // Four draws in every week, used or not, so a week never shifts the next one's numbers.
            var day = random.Next(6);
            var size = random.NextExponential();
            var bulk = random.Next() < 0.0004 ? 25 : 1;
            var occurs = random.Next();
            var weight = model.IsShowcase ? 1 : Network.SeasonalWeight(IsoWeeks[week]);
            if (occurs >= 1 - Math.Exp(-model.Rate * weight) || (model.Stopped && week >= Timeline.StartWeek - StoppedWeeks))
            {
                continue;
            }

            var quantity = part.Unit == Unit.Litres ? 20 * (1 + (int)Math.Floor(size * 0.8)) : 1 + (int)Math.Floor(size * model.Size);
            var peak = model.IsShowcase && IsoWeeks[week] >= model.PeakFrom && IsoWeeks[week] <= model.PeakTo ? model.Peak : 1;
            lines.Add(new DemandLine((7 * week) + day, position, quantity * bulk * peak));
        }

        return lines;
    }

    private static int Opening(int seed, int hub, SimulatedPart part, SeriesModel model)
    {
        var random = new RandomStream(seed, StreamPurpose.Opening, hub, part.Id);
        var (present, amount) = (random.Next() < 0.93, random.Next());
        if (!present)
        {
            return 0;
        }

        if (part.Unit == Unit.Litres)
        {
            return 20 * (2 + (int)Math.Floor(amount * 12));
        }

        return model.Stopped
            ? 2 + (int)Math.Floor(amount * 10)
            : Math.Max(1, (int)Math.Ceiling(model.Rate * (1 + model.Size) * (3 + (amount * 14))));
    }

    /// <summary>The factor on every non-moving position that brings their share of the stock value to 15.5 %.</summary>
    private static double StockFactor(List<SimulatedPart> parts, List<Position> positions, List<bool> moving)
    {
        double still = 0, selling = 0;
        for (var i = 0; i < positions.Count; i++)
        {
            var value = positions[i].OpeningStock * (double)parts[positions[i].Part].UnitCost;
            if (moving[i])
            {
                selling += value;
            }
            else
            {
                still += value;
            }
        }

        return still > 0 ? TargetNonMovingShare * selling / ((1 - TargetNonMovingShare) * still) : 1;
    }

    private static int Adjust(int stock, double factor, Unit unit)
    {
        if (stock == 0)
        {
            return 0;
        }

        return unit == Unit.Litres
            ? 20 * Math.Max(1, (int)Math.Round(stock * factor / 20))
            : Math.Max(1, (int)Math.Round(stock * factor));
    }

    /// <summary>The demand model of one hub and part; a showcase part has its own peak weeks in place of the seasonal weight.</summary>
    private sealed record SeriesModel(bool Stocked, double Rate, double Size, bool Stopped, int PeakFrom, int PeakTo, int Peak)
    {
        public bool IsShowcase => PeakTo > 0;
    }
}
