using System.Diagnostics.Metrics;

namespace SmartSpare.Infrastructure.MasterData;

/// <summary>
/// CSV imports of the catalogues (STAGE_7_PLAN section 7, 7v; ADR 0025): one count per import by catalogue and outcome,
/// for the business dashboard. ServiceDefaults exports the meter (<c>ServiceDefaultsExtensions.MasterDataMeter</c>).
/// </summary>
public sealed class MasterDataMetrics
{
    public const string MeterName = "SmartSpare.MasterData";

    private readonly Counter<long> _imports;

    public MasterDataMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);
        _imports = meterFactory.Create(MeterName).CreateCounter<long>(
            "smartspare.masterdata.imports",
            unit: "{import}",
            description: "Catalogue CSV imports by catalogue and outcome: applied, dry_run, or refused (above the 5 % error gate or an invalid file).");
    }

    /// <summary>The outcome of one import: applied, a dry run, or refused.</summary>
    public static string Outcome(bool succeeded, bool dryRun, bool applied) => (succeeded, dryRun, applied) switch
    {
        (true, true, _) => "dry_run",
        (true, false, true) => "applied",
        _ => "refused",
    };

    /// <summary>One import of <paramref name="catalog"/> ended with <paramref name="outcome"/>.</summary>
    public void Imported(string catalog, string outcome) =>
        _imports.Add(1, new KeyValuePair<string, object?>("catalog", catalog), new KeyValuePair<string, object?>("outcome", outcome));
}
