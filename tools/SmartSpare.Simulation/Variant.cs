namespace SmartSpare.Simulation;

/// <summary>When the AS-IS levels are recalculated (protocol, section 3).</summary>
internal enum Recalculation
{
    April,
    January,
    Every13Weeks,
}

/// <summary>The AS-IS settings: weeks added to the lead time in the minimum, weeks between minimum and maximum, and the recalculation.</summary>
internal sealed record LegacySettings(int MinimumWeeks = 2, int MaximumWeeks = 4, Recalculation Recalculation = Recalculation.April);

/// <summary>Which forecast a SmartSpare run plans with.</summary>
internal enum ForecastPolicy
{
    /// <summary>What production serves: each class by its gate (ADR 0034 amendment 6).</summary>
    Served,

    /// <summary>The best of the BA's five benchmarks for each demand class (protocol, section 8, KPI-02).</summary>
    Benchmark,

    /// <summary>Each series' best method including the model, without the gate; for information only.</summary>
    Ungated,
}

/// <summary>
/// One variant of the protocol: the AS-IS rules (<see cref="Legacy"/> set) or SmartSpare's planning code, with at most one change
/// against its primary run.
/// </summary>
internal sealed record Variant(string Id, int Stage, LegacySettings? Legacy)
{
    public const string AsIs = "asis";
    public const string WithoutTransfers = "smartspare-without-transfers";
    public const string WithTransfers = "smartspare";
    public const string BenchmarkForecast = "smartspare-benchmark-forecast";
    public const string WholePartsSuffix = "-whole-parts-stop";

    public bool Transfers { get; init; }

    public ForecastPolicy Forecast { get; init; }

    public double ServiceLevel { get; init; } = 0.95;

    public DatasetOptions Data { get; init; } = new();

    /// <summary>Unserved demand waits and is served first on arrival, instead of being lost.</summary>
    public bool Backorders { get; init; }

    /// <summary>The planner's history holds requested instead of served units.</summary>
    public bool FullDemandSeen { get; init; }

    /// <summary>Whether the run trains the forecasting model, so that it gets a job of its own.</summary>
    public bool Trains => Legacy is null && Forecast != ForecastPolicy.Benchmark;

    /// <summary>The 28 variants of sections 2, 3, 8 and 9: 4 primary, 11 of the AS-IS grid and 13 sensitivity runs.</summary>
    public static IReadOnlyList<Variant> All { get; } = Build();

    public static Variant Find(string id) =>
        All.FirstOrDefault(v => v.Id == id) ?? throw new ArgumentException($"Unknown variant '{id}'. Known: {string.Join(", ", All.Select(v => v.Id))}.", nameof(id));

    private static List<Variant> Build()
    {
        var asIs = new Variant(AsIs, 1, new LegacySettings());
        var without = new Variant(WithoutTransfers, 1, null);
        var transfers = new Variant(WithTransfers, 1, null) { Transfers = true };
        var all = new List<Variant> { asIs, without, transfers, transfers with { Id = BenchmarkForecast, Forecast = ForecastPolicy.Benchmark } };

        foreach (var minimum in new[] { 2, 4 })
        {
            foreach (var maximum in new[] { 4, 8 })
            {
                foreach (var recalculation in Enum.GetValues<Recalculation>())
                {
                    var settings = new LegacySettings(minimum, maximum, recalculation);
                    if (settings != asIs.Legacy)
                    {
                        all.Add(new Variant($"asis-min{minimum}-max{maximum}-{recalculation.ToString().ToLowerInvariant()}", 2, settings));
                    }
                }
            }
        }

        foreach (var primary in new[] { asIs, without, transfers })
        {
            all.Add(primary with { Id = primary.Id + "-unadjusted-start", Stage = 2, Data = new DatasetOptions(UnadjustedStart: true) });
            all.Add(primary with { Id = primary.Id + WholePartsSuffix, Stage = 2, Data = new DatasetOptions(WholePartsStop: true) });
        }

        foreach (var primary in new[] { asIs, transfers })
        {
            all.Add(primary with { Id = primary.Id + "-backorders", Stage = 2, Backorders = true });
            all.Add(primary with { Id = primary.Id + "-full-demand-seen", Stage = 2, FullDemandSeen = true });
        }

        all.Add(transfers with { Id = WithTransfers + "-service-90", Stage = 2, ServiceLevel = 0.90 });
        all.Add(transfers with { Id = WithTransfers + "-service-98", Stage = 2, ServiceLevel = 0.98 });
        all.Add(transfers with { Id = WithTransfers + "-ungated", Stage = 2, Forecast = ForecastPolicy.Ungated });
        return all;
    }
}
