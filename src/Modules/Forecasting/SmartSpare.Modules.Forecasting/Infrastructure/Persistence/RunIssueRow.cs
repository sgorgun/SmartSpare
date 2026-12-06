using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One issue a forecast run found in its inputs, or its fallback from a missing or corrupt model file (STAGE_8_PLAN 15.8): the
/// code, where (hub, part, demand key, as far as they apply) and a plain-language detail. Written by the run.
/// </summary>
internal sealed class RunIssueRow
{
    public long ForecastRunId { get; set; }

    public int IssueNo { get; set; }

    public string Code { get; set; } = null!;

    public short? WarehouseId { get; set; }

    public long? PartId { get; set; }

    public long? GroupId { get; set; }

    public string Detail { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary><c>forecast.run_issue</c>; grants in <c>db/sql/forecasting/0022_run_issue.sql</c>.</summary>
internal sealed class RunIssueConfiguration : IEntityTypeConfiguration<RunIssueRow>
{
    public void Configure(EntityTypeBuilder<RunIssueRow> builder)
    {
        builder.ToTable("run_issue", "forecast", t =>
        {
            t.HasComment("Per forecast run: the series it skipped because of invalid or unknown input, and a fallback from a missing or corrupt model file, each with a code (STAGE_8_PLAN 15.8). Written only by the run (app_ml).");
            t.HasCheckConstraint("ck_run_issue_code",
                "((code)::text = ANY (ARRAY['NEGATIVE_QUANTITY'::text, 'MISSING_QUANTITY'::text, 'EMPTY_SERIES'::text, 'UNKNOWN_HUB'::text, 'UNKNOWN_PART'::text, 'UNKNOWN_KEY_PART'::text, 'MODEL_UNAVAILABLE'::text]))");
            t.HasCheckConstraint("ck_run_issue_no", "(issue_no >= 1)");
        });
        builder.HasKey(x => new { x.ForecastRunId, x.IssueNo }).HasName("pk_run_issue");
        builder.Property(x => x.ForecastRunId).HasColumnName("forecast_run_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("The forecast run.");
        builder.Property(x => x.IssueNo).HasColumnName("issue_no").HasColumnOrder(1).HasColumnType("integer").ValueGeneratedNever().HasComment("Number of the issue within its run, from 1.");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(2).HasColumnType("character varying(20)")
            .HasComment("NEGATIVE_QUANTITY, MISSING_QUANTITY, EMPTY_SERIES, UNKNOWN_HUB, UNKNOWN_PART and UNKNOWN_KEY_PART skip a series; MODEL_UNAVAILABLE: the series the model would serve took their best baseline.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(3).HasColumnType("smallint").HasComment("Inventory hub id of the series; no cross-module FK; NULL for MODEL_UNAVAILABLE.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(4).HasColumnType("bigint").HasComment("The unknown part (UNKNOWN_PART, UNKNOWN_KEY_PART); no cross-module FK.");
        builder.Property(x => x.GroupId).HasColumnName("group_id").HasColumnOrder(5).HasColumnType("bigint").HasComment("Demand key of the series; no cross-module FK.");
        builder.Property(x => x.Detail).HasColumnName("detail").HasColumnOrder(6).HasColumnType("character varying(500)").HasComment("What was found and what the run did, in plain language.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the issue was recorded.");
        builder.HasOne<ForecastRun>().WithMany().HasForeignKey(x => x.ForecastRunId)
            .HasConstraintName("fk_run_issue_run").OnDelete(DeleteBehavior.Cascade);
    }
}
