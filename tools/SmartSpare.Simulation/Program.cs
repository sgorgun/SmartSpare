using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Simulation;

// The inventory simulation (docs/ml/SIMULATION_PROTOCOL.md):
//   datasets                                     the hashes and properties of the ten datasets as CSV
//   run --seed 2601 --variant smartspare [...]   one or more variants (comma-separated) with one seed, one JSON file each
//   matrix --stage 1|2 [--seed 2699]             the jobs of a stage as JSON for the workflow's matrix
//   checks --input DIR                           the correctness checks and run times, without any result
//   summary --input DIR                          the evaluation of all 280 results as Markdown
var command = args.Length > 0 ? args[0] : "";
var options = args.Skip(1).Chunk(2).Where(p => p.Length == 2 && p[0].StartsWith("--", StringComparison.Ordinal)).ToDictionary(p => p[0][2..], p => p[1]);
var output = options.GetValueOrDefault("output", "");
switch (command)
{
    case "datasets":
        await WriteAsync(string.Join('\n', [string.Join(',', DatasetProperties.Columns), .. Seeds.Full.AsParallel().AsOrdered().Select(PropertiesOf)]) + "\n");
        return 0;
    case "run":
        foreach (var id in options["variant"].Split(','))
        {
            await RunAsync(int.Parse(options["seed"], CultureInfo.InvariantCulture), Variant.Find(id));
        }

        return 0;
    case "matrix":
        Console.WriteLine(JsonSerializer.Serialize(Jobs.Of(int.Parse(options["stage"], CultureInfo.InvariantCulture),
            options.TryGetValue("seed", out var one) ? [int.Parse(one, CultureInfo.InvariantCulture)] : Seeds.Full)));
        return 0;
    case "summary":
        await WriteAsync(new Evaluation(Results()).Report());
        return 0;
    case "checks":
        var results = Results();
        await WriteAsync(RunReport.Of(results));
        return RunReport.Problems(results).Count == 0 ? 0 : 1;
    default:
        await Console.Error.WriteLineAsync("Usage: datasets | run --seed N --variant ID[,ID] --output DIR | matrix --stage 1|2 [--seed N] | checks|summary --input DIR [--output FILE]");
        return 2;
}

List<RunResult> Results() =>
    [.. Directory.EnumerateFiles(options["input"], "*.json", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(f => JsonSerializer.Deserialize<RunResult>(File.ReadAllText(f), RunResult.Json)!)];

static string PropertiesOf(int seed) =>
    DatasetProperties.Of(DatasetGenerator.Generate(seed, new DatasetOptions()), DatasetGenerator.Generate(seed, new DatasetOptions(UnadjustedStart: true))).ToCsv();

async Task RunAsync(int seed, Variant variant)
{
    Seeds.Require(seed);
    var watch = Stopwatch.StartNew();
    var data = DatasetGenerator.Generate(seed, variant.Data);
    var generated = watch.Elapsed.TotalSeconds;
    var settings = FastTreeSettings.Chosen;
    IReplenishmentRules rules = variant.Legacy is { } legacy ? new LegacyRules(data, legacy) : new SmartSpareRules(data, variant, settings);
    watch.Restart();
    var outcome = new Simulator(data, variant, rules).Run(progress: week =>
    {
        if ((week - Timeline.StartWeek) % 13 == 0)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{variant.Id} {seed}: week {week - Timeline.StartWeek + 1} of {Timeline.Weeks - Timeline.StartWeek}, {watch.Elapsed.TotalMinutes:0.0} min"));
        }
    });
    using var process = Process.GetCurrentProcess();
    var result = RunResult.Of(variant, data, Reproducibility.GitCommit ?? "unknown", settings.ToString(), outcome, generated, watch.Elapsed.TotalSeconds,
        process.PeakWorkingSet64 / 1048576.0);
    Directory.CreateDirectory(output);
    await File.WriteAllTextAsync(Path.Combine(output, result.FileName), JsonSerializer.Serialize(result, RunResult.Json) + "\n");
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{variant.Id} {seed}: {result.Checks.Decisions} decisions, {result.Rules.Trainings} trainings, balances of {result.Checks.BalancesVerified} positions verified, {result.RunSeconds / 60:0.0} min; measures {(result.Measures is null ? "withheld (pilot)" : "stored")}"));
}

async Task WriteAsync(string text)
{
    if (output.Length == 0)
    {
        Console.Write(text);
    }
    else
    {
        await File.WriteAllTextAsync(output, text);
    }
}
