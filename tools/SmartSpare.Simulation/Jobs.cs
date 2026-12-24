using System.Text.Json.Serialization;

namespace SmartSpare.Simulation;

/// <summary>One job of the workflow's matrix: a seed and the variants it runs one after the other.</summary>
internal sealed record Job(
    [property: JsonPropertyName("name")] string Name, [property: JsonPropertyName("seed")] int Seed, [property: JsonPropertyName("variants")] string Variants);

/// <summary>
/// The jobs of a stage (protocol, section 11): every primary run and every run with training has a job of its own; the secondary
/// AS-IS runs of a seed share one.
/// </summary>
internal static class Jobs
{
    public static IReadOnlyList<Job> Of(int stage, IReadOnlyList<int> seeds)
    {
        ArgumentNullException.ThrowIfNull(seeds);
        foreach (var seed in seeds)
        {
            Seeds.Require(seed);
        }

        var variants = Variant.All.Where(v => v.Stage == stage).ToList();
        if (variants.Count == 0)
        {
            throw new ArgumentOutOfRangeException(nameof(stage), stage, "The stages are 1 (primary) and 2 (secondary).");
        }

        var jobs = new List<Job>();
        foreach (var seed in seeds)
        {
            jobs.AddRange(variants.Where(v => stage == 1 || v.Trains).Select(v => new Job($"{v.Id} {seed}", seed, v.Id)));
            if (stage == 2)
            {
                jobs.Add(new Job($"AS-IS secondary {seed}", seed, string.Join(',', variants.Where(v => !v.Trains).Select(v => v.Id))));
            }
        }

        return jobs;
    }
}
