using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>A run of the maintenance backtest (PR 8g1b2): its training window and when it ran.</summary>
internal sealed class MaintenanceBacktestRun
{
    public int Id { get; set; }

    public DateOnly FirstWeek { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }
}

/// <summary>One origin, hub and variant of a maintenance backtest run: RMSSE, MASE and bias, and what was scored.</summary>
internal sealed class MaintenanceBacktestResult
{
    public int RunId { get; set; }

    public short OriginNumber { get; set; }

    public DateOnly OriginWeek { get; set; }

    public string OriginSet { get; set; } = null!;

    public short WarehouseId { get; set; }

    public string Variant { get; set; } = null!;

    public decimal? Rmsse { get; set; }

    public decimal? Mase { get; set; }

    public decimal? Bias { get; set; }

    public int SeriesScored { get; set; }

    public int WeeksScored { get; set; }

    public long SnapshotId { get; set; }
}

/// <summary><c>forecast.maintenance_backtest_run</c>; grants in <c>db/sql/forecasting/0017_maintenance_backtest.sql</c>.</summary>
internal sealed class MaintenanceBacktestRunConfiguration : IEntityTypeConfiguration<MaintenanceBacktestRun>
{
    public void Configure(EntityTypeBuilder<MaintenanceBacktestRun> builder)
    {
        builder.ToTable("maintenance_backtest_run", "forecast", t =>
            t.HasComment("A run of the maintenance projection's backtest at the base's rolling origins (STAGE_8_PLAN 2.3, 14.3)."));
        builder.HasKey(x => x.Id).HasName("pk_maintenance_backtest_run");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("integer").UseIdentityByDefaultColumn().HasComment("Run id.");
        builder.Property(x => x.FirstWeek).HasColumnName("first_week").HasColumnOrder(1).HasColumnType("date").HasComment("First week of the 104-week window the origins index.");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasComment("When the run asked for its snapshots.");
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasComment("When its results were stored; NULL while running or after a failure.");
    }
}

/// <summary><c>forecast.maintenance_backtest</c>; grants in <c>db/sql/forecasting/0017_maintenance_backtest.sql</c>.</summary>
internal sealed class MaintenanceBacktestResultConfiguration : IEntityTypeConfiguration<MaintenanceBacktestResult>
{
    public void Configure(EntityTypeBuilder<MaintenanceBacktestResult> builder)
    {
        builder.ToTable("maintenance_backtest", "forecast", t =>
        {
            t.HasComment("The maintenance projection made as of each rolling origin against the planned kits that followed, with and without the attach rate (STAGE_8_PLAN 2.3, 14.3): RMSSE, MASE and scaled bias per origin, hub and variant, for the thesis (8l).");
            t.HasCheckConstraint("ck_maintenance_backtest_variant", "variant IN ('uncalibrated', 'attach_rate')");
            t.HasCheckConstraint("ck_maintenance_backtest_origin_set", "origin_set IN ('validation', 'test')");
            t.HasCheckConstraint("ck_maintenance_backtest_scored", "series_scored >= 0 AND weeks_scored >= 0 AND (series_scored = 0) = (rmsse IS NULL)");
        });
        builder.HasKey(x => new { x.RunId, x.OriginNumber, x.WarehouseId, x.Variant }).HasName("pk_maintenance_backtest");
        builder.Property(x => x.RunId).HasColumnName("run_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Reference to forecast.maintenance_backtest_run.");
        builder.Property(x => x.OriginNumber).HasColumnName("origin_number").HasColumnOrder(1).HasColumnType("smallint").HasComment("Origin 1-8 of the weekly design; 1-6 validation, 7-8 test.");
        builder.Property(x => x.OriginWeek).HasColumnName("origin_week").HasColumnOrder(2).HasColumnType("date").HasComment("Monday of the origin week: the snapshot's as-of and the first forecast week.");
        builder.Property(x => x.OriginSet).HasColumnName("origin_set").HasColumnOrder(3).HasColumnType("character varying(10)").HasComment("validation or test.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(4).HasColumnType("smallint").HasComment("Hub; no cross-module FK.");
        builder.Property(x => x.Variant).HasColumnName("variant").HasColumnOrder(5).HasColumnType("character varying(12)").HasComment("uncalibrated or attach_rate.");
        builder.Property(x => x.Rmsse).HasColumnName("rmsse").HasColumnOrder(6).HasColumnType("numeric(10,4)").HasComment("Mean RMSSE over the scored series; NULL when none had a scale.");
        builder.Property(x => x.Mase).HasColumnName("mase").HasColumnOrder(7).HasColumnType("numeric(10,4)").HasComment("Mean MASE over the scored series.");
        builder.Property(x => x.Bias).HasColumnName("bias").HasColumnOrder(8).HasColumnType("numeric(10,4)").HasComment("Mean scaled bias (positive over-forecasts).");
        builder.Property(x => x.SeriesScored).HasColumnName("series_scored").HasColumnOrder(9).HasColumnType("integer").HasComment("Parts scored (a planned kit before the origin gives the scale).");
        builder.Property(x => x.WeeksScored).HasColumnName("weeks_scored").HasColumnOrder(10).HasColumnType("integer").HasComment("Planned-kit weeks scored: series x horizon.");
        builder.Property(x => x.SnapshotId).HasColumnName("snapshot_id").HasColumnOrder(11).HasColumnType("bigint").HasComment("The backtest snapshot the projection came from.");
        builder.HasOne<MaintenanceBacktestRun>().WithMany().HasForeignKey(x => x.RunId).HasConstraintName("fk_maintenance_backtest_run").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<PlanningSnapshot>().WithMany().HasForeignKey(x => x.SnapshotId).HasConstraintName("fk_maintenance_backtest_snapshot").OnDelete(DeleteBehavior.Restrict);
    }
}
