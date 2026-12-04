using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One hub x part plan of a forecast run (STAGE_8_PLAN 5.1-5.2): what served it, σ, the lead time and the policy used, the safety
/// stock and reorder point, and the NFR08 drivers over the cover period. Written by the run (binary COPY).
/// </summary>
internal sealed class SeriesPlanRow
{
    public long ForecastRunId { get; set; }

    public short WarehouseId { get; set; }

    public long PartId { get; set; }

    public long? GroupId { get; set; }

    public bool Pooled { get; set; }

    public string? Method { get; set; }

    public string? DemandClassCode { get; set; }

    public decimal MeanWeeklyDemand { get; set; }

    public decimal Sigma { get; set; }

    public decimal LeadTimeWeeks { get; set; }

    public string LeadTimeSource { get; set; } = null!;

    public decimal Z { get; set; }

    public short ReviewWeeks { get; set; }

    public decimal SafetyStockQty { get; set; }

    public string SafetyStockSource { get; set; } = null!;

    public decimal ReorderPointQty { get; set; }

    public decimal BaseOverReview { get; set; }

    public decimal MaintenanceOverCover { get; set; }

    public decimal LeadTimeBuffer { get; set; }
}

/// <summary><c>forecast.series_plan</c>; grants in <c>db/sql/forecasting/0020_forecast_run.sql</c>.</summary>
internal sealed class SeriesPlanConfiguration : IEntityTypeConfiguration<SeriesPlanRow>
{
    public void Configure(EntityTypeBuilder<SeriesPlanRow> builder)
    {
        builder.ToTable("series_plan", "forecast", t =>
        {
            t.HasComment("Per forecast run, hub and part: the served method, sigma, lead time and policy, safety stock, reorder point and the NFR08 drivers (STAGE_8_PLAN 5.1-5.2).");
            t.HasCheckConstraint("ck_series_plan_quantities", "((mean_weekly_demand >= (0)::numeric) AND (sigma >= (0)::numeric) AND (lead_time_weeks >= (0)::numeric) AND (safety_stock_qty >= (0)::numeric) AND (reorder_point_qty >= (0)::numeric) AND (base_over_review >= (0)::numeric) AND (maintenance_over_cover >= (0)::numeric) AND (lead_time_buffer >= (0)::numeric))");
            t.HasCheckConstraint("ck_series_plan_lead_time_source", "((lead_time_source)::text = ANY (ARRAY['supplier'::text, 'default'::text, 'none'::text]))");
            t.HasCheckConstraint("ck_series_plan_safety_stock_source", "((safety_stock_source)::text = ANY (ARRAY['computed'::text, 'planner'::text]))");
            t.HasCheckConstraint("ck_series_plan_review", "((review_weeks >= 1) AND (review_weeks <= 4))");
        });
        builder.HasKey(x => new { x.ForecastRunId, x.WarehouseId, x.PartId }).HasName("pk_series_plan");
        builder.Property(x => x.ForecastRunId).HasColumnName("forecast_run_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("The forecast run.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory hub id; no cross-module FK.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Part id; no cross-module FK.");
        builder.Property(x => x.GroupId).HasColumnName("group_id").HasColumnOrder(3).HasColumnType("bigint")
            .HasComment("Demand key of the series that served the part; NULL for a part with maintenance demand only.");
        builder.Property(x => x.Pooled).HasColumnName("pooled").HasColumnOrder(4).HasColumnType("boolean").HasComment("TRUE when the series pools several parts (ADR 0027).");
        builder.Property(x => x.Method).HasColumnName("method").HasColumnOrder(5).HasColumnType("character varying(15)")
            .HasComment("The served method (forecast_method's names); NULL for maintenance only.");
        builder.Property(x => x.DemandClassCode).HasColumnName("demand_class_code").HasColumnOrder(6).HasColumnType("character varying(15)").HasComment("Demand class of the series.");
        builder.Property(x => x.MeanWeeklyDemand).HasColumnName("mean_weekly_demand").HasColumnOrder(7).HasColumnType("numeric(12,3)")
            .HasComment("Mean weekly total forecast (base + maintenance) over the lead time.");
        builder.Property(x => x.Sigma).HasColumnName("sigma").HasColumnOrder(8).HasColumnType("numeric(12,3)")
            .HasComment("σ: the series' one-step RMSE floored at its class median, scaled by the part's share.");
        builder.Property(x => x.LeadTimeWeeks).HasColumnName("lead_time_weeks").HasColumnOrder(9).HasColumnType("numeric(12,3)").HasComment("Lead time L in weeks.");
        builder.Property(x => x.LeadTimeSource).HasColumnName("lead_time_source").HasColumnOrder(10).HasColumnType("character varying(8)")
            .HasComment("supplier = the primary supplier's lead time; default = the dealer's default; none = no lead time known yet.");
        builder.Property(x => x.Z).HasColumnName("z").HasColumnOrder(11).HasColumnType("numeric(5,3)").HasComment("Safety factor of the policy's service level.");
        builder.Property(x => x.ReviewWeeks).HasColumnName("review_weeks").HasColumnOrder(12).HasColumnType("smallint").HasComment("Review period R of the policy.");
        builder.Property(x => x.SafetyStockQty).HasColumnName("safety_stock_qty").HasColumnOrder(13).HasColumnType("numeric(12,3)")
            .HasComment("SS = z · σ · √(L + R), or the planner's level (safety_stock_source = planner).");
        builder.Property(x => x.SafetyStockSource).HasColumnName("safety_stock_source").HasColumnOrder(14).HasColumnType("character varying(8)")
            .HasComment("computed, or planner when a planner set the level (STAGE_8_PLAN 14.2).");
        builder.Property(x => x.ReorderPointQty).HasColumnName("reorder_point_qty").HasColumnOrder(15).HasColumnType("numeric(12,3)").HasComment("ROP = mean weekly demand · L + SS.");
        builder.Property(x => x.BaseOverReview).HasColumnName("base_over_review").HasColumnOrder(16).HasColumnType("numeric(12,3)").HasComment("(a) base demand over R.");
        builder.Property(x => x.MaintenanceOverCover).HasColumnName("maintenance_over_cover").HasColumnOrder(17).HasColumnType("numeric(12,3)").HasComment("(b) maintenance demand over R + L.");
        builder.Property(x => x.LeadTimeBuffer).HasColumnName("lead_time_buffer").HasColumnOrder(18).HasColumnType("numeric(12,3)").HasComment("(c) base demand over L.");
        builder.HasOne<ForecastRun>().WithMany().HasForeignKey(x => x.ForecastRunId)
            .HasConstraintName("fk_series_plan_run").OnDelete(DeleteBehavior.Cascade);
    }
}
