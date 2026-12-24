using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSpare.Simulation;

/// <summary>The seeds of the protocol, section 10.</summary>
internal static class Seeds
{
    /// <summary>The pilot checks correctness and run time only; its measures are never written anywhere.</summary>
    public const int Pilot = 2699;

    public static readonly IReadOnlyList<int> Full = [.. Enumerable.Range(2601, 10)];

    public static void Require(int seed)
    {
        if (seed != Pilot && !Full.Contains(seed))
        {
            throw new ArgumentOutOfRangeException(nameof(seed), seed, "The protocol allows the seeds 2601 to 2610 and the pilot seed 2699.");
        }
    }
}

/// <summary>
/// The stored result of one run: commit, seed, dataset hash, settings, checks and times, and the measures. For the pilot seed the
/// measures are null: its fill rates must not be known before the full run (protocol, section 10).
/// </summary>
internal sealed record RunResult(
    string Variant, int Seed, string Commit, string DatasetSha256, Variant Settings, string ModelSettings, RunChecks Checks, RuleRecord Rules,
    double GenerateSeconds, double RunSeconds, double PeakMemoryMb, RunMeasures? Measures)
{
    public static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public string FileName => string.Create(CultureInfo.InvariantCulture, $"{Variant}_{Seed}.json");

    public static RunResult Of(
        Variant variant, Dataset data, string commit, string modelSettings, SimulationOutcome outcome, double generateSeconds, double runSeconds, double peakMemoryMb)
    {
        ArgumentNullException.ThrowIfNull(variant);
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(outcome);
        return new RunResult(variant.Id, data.Seed, commit, data.Sha256(), variant, modelSettings, outcome.Checks, outcome.Rules, generateSeconds, runSeconds, peakMemoryMb,
            data.Seed == Seeds.Pilot ? null : outcome.Measures.ToResult());
    }
}
