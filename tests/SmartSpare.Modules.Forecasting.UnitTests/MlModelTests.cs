using System.IO.Compression;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Ml;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// The model's features (STAGE_8_PLAN 3.2) and the reproducibility of training (ADR 0034 amendment 4), on a small synthetic
/// slice: the full 2,000-SKU backtest runs only in its own CI job.
/// </summary>
public sealed class MlModelTests
{
    private static readonly SeriesContext Context = new("VLN", "OIL_FILTER", "JD", DemandClass.Intermittent, 0);

    [Fact]
    public void Features_are_computed_from_the_periods_before_the_forecast_time_only()
    {
        double[] values = [0, 2, 0, 0, 4, 0, 0, 6, 0, 0, 0, 3, 0, 5, 9, 9];

        var row = FeatureBuilder.Row(0, values, Context, t: 14, h: 1, seasonalPeriod: 4, label: 0);

        row.Lag1.ShouldBe(5f, "period 13");
        row.Lag2.ShouldBe(0f);
        row.Lag4.ShouldBe(0f, "period 10");
        row.Mean4.ShouldBe((0 + 3 + 0 + 5) / 4f, "periods 10-13");
        row.NonZeroRate13.ShouldBe(5 / 13f, "periods 1-13 hold 2, 4, 6, 3, 5");
        row.PeriodsSinceDemand.ShouldBe(1f);
        row.MeanDemandSize.ShouldBe((2 + 4 + 6 + 3 + 5) / 5f);
        row.DemandClass.ShouldBe("INTERMITTENT");

        var changedFuture = values.ToArray();
        changedFuture[14] = 100;
        changedFuture[15] = 100;
        FeatureBuilder.Row(0, changedFuture, Context, 14, 1, 4, 0).ShouldBe(row, "what happens from the forecast time on never leaks into the features");
    }

    [Fact]
    public void The_season_position_of_the_target_period_is_encoded_as_sine_and_cosine()
    {
        double[] values = [.. Enumerable.Repeat(1.0, 20)];

        var quarter = FeatureBuilder.Row(0, values, Context with { FirstSeasonPosition = 0 }, t: 13, h: 1, seasonalPeriod: 4, label: 0);

        // Target period 13 in a season of 4: position 1, a quarter of the way round.
        quarter.SeasonSin.ShouldBe(1f, 1e-6f);
        quarter.SeasonCos.ShouldBe(0f, 1e-6f);
    }

    [Fact]
    public void Forecast_rows_built_once_per_series_equal_the_rows_built_per_horizon_value_for_value()
    {
        // STAGE_8_PLAN 15.4: the history features are computed once per series; every recorded E1 figure depends on the rows
        // being exactly the same, so every field of every horizon is compared, with the calendar and peer groups on.
        var calendar = new AgroCalendar([
            .. Enumerable.Range(1, 26).Select(w => new AgroCalendarWeek(w, "WINTER_REPAIR", 0.7)),
            .. Enumerable.Range(27, 6).Select(w => new AgroCalendarWeek(w, AgroCalendar.HarvestPhase, 1.8)),
            .. Enumerable.Range(33, 21).Select(w => new AgroCalendarWeek(w, "AUTUMN_TILLAGE", 0.9)),
        ]);
        var series = SyntheticSlice(6, 104);
        foreach (var (values, s) in series.Select((v, s) => (v, s)))
        {
            var context = Context with { FirstSeasonPosition = 11 * s, Calendar = calendar, Peers = series[(s + 1) % series.Count] };
            foreach (var origin in new[] { 13, 64, 92, 104 })
            {
                var shared = FeatureBuilder.ForecastRows(s, values, context, origin, 12, 52);

                shared.ShouldBe([.. Enumerable.Range(1, 12).Select(h => FeatureBuilder.Row(s, values, context, origin, h, 52, 0))]);
            }
        }

        FeatureBuilder.ForecastRows(0, series[0], Context, 64, 0, 52).ShouldBeEmpty();
    }

    [Fact]
    public void Training_rows_only_have_targets_before_the_origin_and_the_same_seed_draws_the_same_horizons()
    {
        var series = SyntheticSlice(5, 60);
        var contexts = series.Select(_ => Context).ToList();

        var rows = FeatureBuilder.TrainingRows(series, contexts, origin: 48, horizon: 12, seasonalPeriod: 52, seed: 7);

        rows.ShouldAllBe(r => r.Time + r.Horizon - 1 < 48 && r.Time >= FeatureBuilder.MinHistory && r.Horizon >= 1 && r.Horizon <= 12);
        rows.ShouldAllBe(r => r.Label == (float)series[r.SeriesIndex][r.Time + r.Horizon - 1]);
        FeatureBuilder.TrainingRows(series, contexts, 48, 12, 52, 7).ShouldBe(rows);
        FeatureBuilder.TrainingRows(series, contexts, 48, 12, 52, 8).Select(r => r.Horizon).ShouldNotBe(rows.Select(r => r.Horizon));
        Should.Throw<ArgumentException>(() => FeatureBuilder.TrainingRows(series, contexts.Take(1).ToList(), 48, 12, 52, 7));
    }

    [Fact]
    public void The_same_rows_and_seed_train_the_same_model_with_the_same_forecasts()
    {
        var series = SyntheticSlice(30, 80);
        var contexts = series.Select((_, i) => Context with { Hub = i % 2 == 0 ? "VLN" : "KLP" }).ToList();
        var rows = FeatureBuilder.TrainingRows(series, contexts, 68, 12, 52, 2026);
        var settings = FastTreeSettings.Default with { Trees = 40 };

        var first = FastTreeModel.Train(rows, settings);
        var second = FastTreeModel.Train(rows, settings);

        second.Sha256.ShouldBe(first.Sha256, "single-threaded and seeded training is reproducible (ADR 0034 amendment 4)");
        var forecastRows = FeatureBuilder.ForecastRows(0, series[0], contexts[0], 68, 12, 52);
        FastTreeModel.Predict(second.Content, forecastRows).ShouldBe(FastTreeModel.Predict(first.Content, forecastRows));
        first.TrainingRows.ShouldBe(rows.Count);
        first.Sha256.ShouldMatch("^[0-9a-f]{64}$");
    }

    [Fact]
    public void Rows_that_never_sell_no_longer_drive_the_scores_to_overflow_and_every_round_grows_a_tree()
    {
        // Finding F12: zero-only leaves fell by ML.NET's default maximum output (100) a round, until exp((1 - p) s) overflowed,
        // the gradient became NaN and no further tree grew. Sixty of these seventy series never sell.
        var series = SyntheticSlice(10, 80).Concat(Enumerable.Range(0, 60).Select(_ => (IReadOnlyList<double>)new double[80])).ToList();
        var contexts = series.Select((_, i) => Context with { Hub = i < 10 ? "VLN" : "KLP" }).ToList();
        var rows = FeatureBuilder.TrainingRows(series, contexts, 68, 12, 52, 2026);

        var model = FastTreeModel.Train(rows, new FastTreeSettings(150, 24, 5, 0.197, 1.83, 2026));

        model.Ensemble.Trees.ShouldBe(150, "no round fails to grow a tree");
    }

    [Fact]
    public void Every_set_the_search_can_draw_keeps_the_tweedie_gradient_finite()
    {
        foreach (var trees in new[] { 100, 300, 600 })
        {
            foreach (var power in new[] { 1.1, 1.5, 1.83, 1.9 })
            {
                FastTreeModel.ScoreBound(FastTreeSettings.Default with { Trees = trees, TweediePower = power })
                    .ShouldBeLessThan(FastTreeModel.OverflowExponent, $"{trees} trees at power {power}");
            }
        }

        Should.Throw<ArgumentException>(() => FastTreeModel.Train(
            FeatureBuilder.TrainingRows(SyntheticSlice(2, 40), [Context, Context], 30, 4, 52, 1), FastTreeSettings.Default with { Trees = 5000 }));
    }

    [Fact]
    public void The_trained_ensemble_reports_how_many_trees_it_holds_and_the_setting_reaches_the_trainer()
    {
        var series = SyntheticSlice(30, 80);
        var contexts = series.Select((_, i) => Context with { Hub = i % 2 == 0 ? "VLN" : "KLP" }).ToList();
        var rows = FeatureBuilder.TrainingRows(series, contexts, 68, 12, 52, 2026);

        var ten = FastTreeModel.Train(rows, FastTreeSettings.Default with { Trees = 10 });
        var twenty = FastTreeModel.Train(rows, FastTreeSettings.Default with { Trees = 20 });

        ten.Ensemble.Trees.ShouldBe(10, "NumberOfTrees reaches FastTree (the learning curve's evidence, ADR 0034 amendment 7)");
        twenty.Ensemble.Trees.ShouldBe(20);
        twenty.Ensemble.LastTreeLeaves.ShouldBeGreaterThan(1);
        twenty.Ensemble.LastTreeGain.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Forecasts_are_never_negative_and_follow_a_steady_series()
    {
        var steady = Enumerable.Range(0, 30).Select(_ => (IReadOnlyList<double>)Enumerable.Repeat(3.0, 80).ToArray()).ToList();
        var contexts = steady.Select(_ => Context with { Class = DemandClass.Smooth }).ToList();
        var model = FastTreeModel.Train(FeatureBuilder.TrainingRows(steady, contexts, 68, 12, 52, 1), FastTreeSettings.Default with { Trees = 40 });

        var forecast = FastTreeModel.Predict(model.Content, FeatureBuilder.ForecastRows(0, steady[0], contexts[0], 68, 12, 52));

        forecast.Length.ShouldBe(12);
        forecast.ShouldAllBe(f => f >= 0 && Math.Abs(f - 3) < 0.5);
        FastTreeModel.Predict(model.Content, []).ShouldBeEmpty();
        Should.Throw<ArgumentException>(() => FastTreeModel.Train([], FastTreeSettings.Default));
    }

    [Fact]
    public void The_model_hash_covers_the_entries_not_the_zip_timestamps()
    {
        var early = Zip(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "same content");
        var late = Zip(new DateTimeOffset(2026, 12, 2, 0, 0, 0, TimeSpan.Zero), "same content");

        early.ShouldNotBe(late, "the containers differ by their timestamps");
        FastTreeModel.Hash(late).ShouldBe(FastTreeModel.Hash(early));
        FastTreeModel.Hash(Zip(new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), "other content")).ShouldNotBe(FastTreeModel.Hash(early));
    }

    /// <summary>Intermittent series from a seeded generator: about one period in three has a demand of 1 to 6.</summary>
    private static List<IReadOnlyList<double>> SyntheticSlice(int count, int length)
    {
        var random = new Random(42);
        return [.. Enumerable.Range(0, count).Select(_ => (IReadOnlyList<double>)Enumerable.Range(0, length)
            .Select(_ => random.NextDouble() < 0.35 ? random.Next(1, 7) : 0.0).ToArray())];
    }

    private static byte[] Zip(DateTimeOffset written, string content)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("Model/Weights.bin");
            entry.LastWriteTime = written;
            using var writer = new StreamWriter(entry.Open());
            writer.Write(content);
        }

        return stream.ToArray();
    }
}
