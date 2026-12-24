using System.Globalization;
using System.Text.RegularExpressions;

namespace SmartSpare.Simulation;

/// <summary>The dataset S1 (SIMULATION_PROTOCOL.md, sections 4 to 6): reproducible, independent per series, by the demo's rules.</summary>
public sealed partial class DatasetTests
{
    private const int Parts = 200;

    /// <summary>The last ISO week of each step of the seasonal weights.</summary>
    private static readonly int[] SeasonEnds = [5, 13, 19, 26, 39, 46];

    private static string Repository { get; } = Root(AppContext.BaseDirectory);

    [Fact]
    public void The_timeline_is_the_protocol_s()
    {
        Timeline.HistoryStart.DayOfWeek.ShouldBe(DayOfWeek.Monday);
        Timeline.Monday(Timeline.StartWeek).ShouldBe(new DateOnly(2023, 10, 2));
        Timeline.Monday(Timeline.FirstMeasuredWeek).ShouldBe(new DateOnly(2024, 1, 1));
        Timeline.Monday(Timeline.Weeks).AddDays(-1).ShouldBe(new DateOnly(2025, 12, 28));
    }

    [Fact]
    public void The_committed_hashes_and_properties_of_the_ten_datasets_are_reproduced()
    {
        var lines = File.ReadAllLines(Path.Combine(Repository, "tools", "SmartSpare.Simulation", "datasets.csv"));

        lines[0].ShouldBe(string.Join(',', DatasetProperties.Columns));
        lines.Skip(1).Select(l => int.Parse(l.Split(',')[0], CultureInfo.InvariantCulture)).ShouldBe(Seeds.Full);
        lines.Skip(1).ShouldBe(Seeds.Full.AsParallel().AsOrdered().Select(s =>
            DatasetProperties.Of(DatasetGenerator.Generate(s, new DatasetOptions()), DatasetGenerator.Generate(s, new DatasetOptions(UnadjustedStart: true))).ToCsv()));
    }

    [Fact]
    public void A_series_keeps_its_demand_when_the_number_of_parts_or_a_sensitivity_run_changes()
    {
        var small = DatasetGenerator.Generate(9001, new DatasetOptions(), Parts);
        var large = DatasetGenerator.Generate(9001, new DatasetOptions(), Parts + 50);
        var wholeParts = DatasetGenerator.Generate(9001, new DatasetOptions(WholePartsStop: true), Parts);

        Lines(large).Where(l => l.Part <= Parts).ShouldBe(Lines(small));
        var stopped = small.Positions.Concat(wholeParts.Positions).Where(p => p.Stopped).Select(p => (p.Hub, small.Parts[p.Part].Id)).ToHashSet();
        Lines(wholeParts).Where(l => !stopped.Contains((l.Hub, l.Part))).ShouldBe(Lines(small).Where(l => !stopped.Contains((l.Hub, l.Part))));
    }

    [Fact]
    public void Stopped_series_have_no_demand_from_52_weeks_before_the_start_and_whole_parts_stop_at_every_hub()
    {
        var series = DatasetGenerator.Generate(9002, new DatasetOptions(), Parts);
        var wholeParts = DatasetGenerator.Generate(9002, new DatasetOptions(WholePartsStop: true), Parts);

        foreach (var data in new[] { series, wholeParts })
        {
            data.Positions.Count(p => p.Stopped).ShouldBeGreaterThan(0);
            data.Demand.Where(d => data.Positions[d.Position].Stopped).ShouldAllBe(d => d.Day < 7 * (Timeline.StartWeek - 52));
        }

        wholeParts.Positions.GroupBy(p => p.Part).ShouldAllBe(g => g.Select(p => p.Stopped).Distinct().Count() == 1);
        series.Positions.GroupBy(p => p.Part).ShouldContain(g => g.Select(p => p.Stopped).Distinct().Count() == 2);
    }

    [Fact]
    public void Quantities_follow_the_units_and_the_supplier_s_terms_the_part()
    {
        var data = DatasetGenerator.Generate(9003, new DatasetOptions(), Parts);

        data.Demand.ShouldAllBe(d => d.Quantity > 0 && d.Day % 7 < 6);
        data.Demand.Where(d => data.Parts[data.Positions[d.Position].Part].Unit == Unit.Litres).ShouldAllBe(d => d.Quantity % 20 == 0);
        data.Positions.ShouldAllBe(p => p.OpeningStock >= 0);
        data.Parts.ShouldAllBe(p => p.LeadDays >= 21 && p.LeadDays <= 56);
        data.Parts.Where(p => p.Unit == Unit.Litres).ShouldAllBe(p => p.Moq == 20 && p.PackSize == 20);
        data.Positions.Count(p => p.Hub == 0).ShouldBe(Parts, "the central hub stocks every part");
    }

    [Fact]
    public void The_start_is_adjusted_to_the_non_moving_share_of_the_BA_only_where_nothing_sold_for_52_weeks()
    {
        var adjusted = DatasetGenerator.Generate(9004, new DatasetOptions());
        var unadjusted = DatasetGenerator.Generate(9004, new DatasetOptions(UnadjustedStart: true));
        var moving = adjusted.Demand.Where(d => d.Day >= 7 * (Timeline.StartWeek - 52) && d.Day < 7 * Timeline.StartWeek).Select(d => d.Position).ToHashSet();

        unadjusted.StockFactor.ShouldBe(1);
        adjusted.Demand.ShouldBe(unadjusted.Demand);
        for (var i = 0; i < adjusted.Positions.Count; i++)
        {
            if (moving.Contains(i))
            {
                adjusted.Positions[i].ShouldBe(unadjusted.Positions[i]);
            }
        }

        DatasetProperties.Of(adjusted, unadjusted).NonMoving.ShouldBe(DatasetGenerator.TargetNonMovingShare, 0.002);
    }

    [Fact]
    public void Hubs_distances_categories_and_the_calendar_are_those_of_the_seed_scripts()
    {
        var warehouses = File.ReadAllText(Path.Combine(Repository, "db", "sql", "inventory", "seed_warehouses.sql"));
        var reference = File.ReadAllText(Path.Combine(Repository, "db", "sql", "platform", "seed_ref.sql"));

        HubRow().Matches(warehouses).Select(m => m.Groups[1].Value).ShouldBe(Network.Hubs.Select(h => h.Code));
        DistanceRow().Matches(warehouses).Select(m => (m.Groups[1].Value, m.Groups[2].Value, int.Parse(m.Groups[3].Value, CultureInfo.InvariantCulture)))
            .ShouldBe(Network.Distances);
        CategoryRow().Matches(reference).Select(m => m.Groups[1].Value).ShouldBe(Network.Categories);
        var calendar = reference[reference.IndexOf("INSERT INTO ref.agro_calendar_week", StringComparison.Ordinal)..];
        CalendarWeight().Matches(calendar).Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)))
            .ShouldBe(SeasonEnds.Select(w => (w, Network.SeasonalWeight(w))));
        CalendarPhase().Matches(calendar).Select(m => (int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture), m.Groups[2].Value))
            .ShouldBe(SeasonEnds.Select(w => (w, Network.Phase(w))));
        (Network.SeasonalWeight(47), Network.Phase(47)).ShouldBe((0.50, "WINTER_REPAIR"));
        var uc01 = Network.Routes.Single(r => r is { FromWarehouseId: 3, ToWarehouseId: 5 });
        (uc01.TransitHours, uc01.CostEur).ShouldBe((18m, 45m), "Klaipėda to Panevėžys, 210 km (UC01)");
        Network.Routes.Count.ShouldBe(42);
    }

    private static IEnumerable<(int Hub, long Part, int Day, int Quantity)> Lines(Dataset data) =>
        data.Demand.Select(d => (data.Positions[d.Position].Hub, data.Parts[data.Positions[d.Position].Part].Id, d.Day, d.Quantity))
            .OrderBy(l => l.Hub).ThenBy(l => l.Id).ThenBy(l => l.Day).Select(l => (l.Hub, l.Id, l.Day, l.Quantity));

    private static string Root(string directory) =>
        File.Exists(Path.Combine(directory, "SmartSpare.slnx")) ? directory : Root(Path.GetDirectoryName(directory) ?? throw new InvalidOperationException("No repository root."));

    [GeneratedRegex(@"^\s+\('([A-Z]{3})', '[^']+',\s*'[^']+',\s*(?:true|false)", RegexOptions.Multiline)]
    private static partial Regex HubRow();

    [GeneratedRegex(@"\('([A-Z]{3})','([A-Z]{3})',(\d+)\)")]
    private static partial Regex DistanceRow();

    [GeneratedRegex(@"^\s+\('([A-Z_]+)',\s+'[^']+',\s*'(?:FILTERS|LUBRICANTS|DRIVE|CUTTING|SOIL|SEEDING|HYDRAULICS|ELECTRICAL)'\)", RegexOptions.Multiline)]
    private static partial Regex CategoryRow();

    [GeneratedRegex(@"WHEN w <= (\d+)\s+THEN ([\d.]+)")]
    private static partial Regex CalendarWeight();

    [GeneratedRegex(@"WHEN w <= (\d+)\s+THEN '([A-Z_]+)'")]
    private static partial Regex CalendarPhase();
}
