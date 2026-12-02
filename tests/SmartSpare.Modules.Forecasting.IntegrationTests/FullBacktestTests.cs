using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The full backtest on the demo data (STAGE_8_PLAN 4.2, ADR 0034 amendment 4): run only by <c>tools/ml_backtest.sh</c> in its
/// own CI job, against a database it prepared (T001 at 2,000 SKUs, Forecasting's copies filled from the ledger). Trains with
/// the default settings and writes the per-class results of the validation origins only to <c>backtest.md</c> and
/// <c>backtest.csv</c>: the test results stay stored and are reported once, for the final configuration (STAGE_8_PLAN 15.15).
/// </summary>
[Trait("Category", "FullBacktest")]
public sealed class FullBacktestTests
{
    /// <summary>The job's time budget for training and the backtest (the CI job itself stops at 45 minutes).</summary>
    private static readonly TimeSpan Budget = TimeSpan.FromMinutes(30);

    [Fact]
    public async Task The_demo_data_backtests_every_method_within_the_time_budget()
    {
        var connection = Environment.GetEnvironmentVariable("FULL_BACKTEST_CONNECTION");
        Assert.SkipWhen(string.IsNullOrEmpty(connection), "Runs only in the ml-backtest CI job (tools/ml_backtest.sh).");
        var output = Environment.GetEnvironmentVariable("FULL_BACKTEST_OUTPUT") ?? ".";
        var ct = TestContext.Current.CancellationToken;

        await using var context = ForecastingDatabase.Instance.CreateContext(connection);
        var trainer = new ModelTrainer(context, new EfUnitOfWork<ForecastingDbContext>(context), new DatabaseModelStore(context),
            TimeProvider.System, NullLogger<ModelTrainer>.Instance);
        var outcome = await trainer.TrainAsync(FastTreeSettings.Default, ct);

        var ids = outcome.Classes.Select(c => c.ModelVersionId).ToList();
        var rows = await context.Set<BenchmarkResult>().AsNoTracking().Where(b => ids.Contains(b.ModelVersionId) && b.OriginSet == "validation")
            .OrderBy(b => b.DemandClassCode).ThenBy(b => b.OriginSet).ThenBy(b => b.Rmsse).ToListAsync(ct);
        await WriteAsync(output, outcome, rows, ct);

        outcome.Duration.ShouldBeLessThan(Budget, "the full backtest stays within its time budget");
        outcome.SeriesCount.ShouldBeGreaterThan(1000);
        rows.Select(r => r.Method).Distinct().Count().ShouldBe(9);
    }

    private static async Task WriteAsync(string output, TrainingOutcome outcome, IReadOnlyList<BenchmarkResult> rows, CancellationToken ct)
    {
        Directory.CreateDirectory(output);
        var csv = new StringBuilder("demand_class,origin_set,method,series,rmsse,mase,bias\n");
        foreach (var r in rows)
        {
            csv.Append(CultureInfo.InvariantCulture, $"{r.DemandClassCode},{r.OriginSet},{r.Method},{r.SeriesCount},{r.Rmsse},{r.Mase},{r.Bias}\n");
        }

        var md = new StringBuilder();
        md.Append(CultureInfo.InvariantCulture, $"## Forecast backtest\n\n{outcome.SeriesCount} series, model `{outcome.ModelSha256}`, {outcome.Duration.TotalMinutes:0.0} min.\n\n");
        md.Append("Validation origins 1-6 only; the test origins are reported once, for the final configuration (STAGE_8_PLAN 15.15).\n\n");
        md.Append("| Class | Model version | Series | Model validation RMSSE | Promoted |\n|---|---:|---:|---:|---|\n");
        foreach (var c in outcome.Classes)
        {
            md.Append(CultureInfo.InvariantCulture, $"| {c.Class} | {c.ModelVersionId} | {c.SeriesCount} | {c.ValidationRmsse:0.000} | {(c.Promoted ? "yes" : "no")} |\n");
        }

        md.Append("\n| Class | Set | Method | Series | RMSSE | MASE | Bias |\n|---|---|---|---:|---:|---:|---:|\n");
        foreach (var r in rows)
        {
            md.Append(CultureInfo.InvariantCulture, $"| {r.DemandClassCode} | {r.OriginSet} | {r.Method} | {r.SeriesCount} | {r.Rmsse:0.000} | {r.Mase:0.000} | {r.Bias:0.000} |\n");
        }

        await File.WriteAllTextAsync(Path.Combine(output, "backtest.csv"), csv.ToString(), ct);
        await File.WriteAllTextAsync(Path.Combine(output, "backtest.md"), md.ToString(), ct);
    }
}
