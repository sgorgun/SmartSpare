using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// The backtest of one series (hub x demand key) in a training (STAGE_8_PLAN 4.2, 4.4): the method it chose on the validation
/// origins and how that method did on the test origins. Kept with the model version of the series' demand class.
/// </summary>
internal sealed class BacktestSeries
{
    public int ModelVersionId { get; set; }

    public short WarehouseId { get; set; }

    public long GroupId { get; set; }

    public string DemandClassCode { get; set; } = null!;

    public ForecastMethod SelectedMethod { get; set; }

    public bool ByClassFallback { get; set; }

    public decimal? ValidationRmsse { get; set; }

    public decimal? TestRmsse { get; set; }

    public decimal? TestMase { get; set; }

    public decimal? TestBias { get; set; }

    /// <summary>The series' best of the eight baselines on the validation origins: served when its class fails the gate.</summary>
    public ForecastMethod? FallbackMethod { get; set; }

    /// <summary>σ of the series' own choice: one-step RMSE on the validation origins, floored at the class median.</summary>
    public decimal? SigmaChoice { get; set; }

    /// <summary>σ of the series' fallback baseline, likewise.</summary>
    public decimal? SigmaFallback { get; set; }
}

/// <summary><c>forecast.backtest_series</c>; grants in <c>db/sql/forecasting/0010_training_results.sql</c>.</summary>
internal sealed class BacktestSeriesConfiguration : IEntityTypeConfiguration<BacktestSeries>
{
    public void Configure(EntityTypeBuilder<BacktestSeries> builder)
    {
        builder.ToTable("backtest_series", "forecast", t =>
            t.HasComment("Per series (hub x demand key) of a training: the method chosen on the validation origins and its scores on the held-out test origins (STAGE_8_PLAN 4.2)."));
        builder.HasKey(x => new { x.ModelVersionId, x.WarehouseId, x.GroupId }).HasName("pk_backtest_series");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Model version of the series' demand class.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory hub id; no cross-module FK.");
        builder.Property(x => x.GroupId).HasColumnName("group_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Demand key: the series' group (a part id).");
        builder.Property(x => x.DemandClassCode).HasColumnName("demand_class_code").HasColumnOrder(3).HasColumnType("character varying(15)").HasComment("Demand class of the series.");
        builder.Property(x => x.SelectedMethod).HasColumnName("selected_method").HasColumnOrder(4).HasComment("Method with the lowest mean validation RMSSE, or the class's best.");
        builder.Property(x => x.ByClassFallback).HasColumnName("by_class_fallback").HasColumnOrder(5).HasColumnType("boolean").HasComment("TRUE when the series had too little history and took its class's best method.");
        builder.Property(x => x.ValidationRmsse).HasColumnName("validation_rmsse").HasColumnOrder(6).HasColumnType("numeric(10,4)").HasComment("Mean RMSSE of the selected method on the validation origins.");
        builder.Property(x => x.TestRmsse).HasColumnName("test_rmsse").HasColumnOrder(7).HasColumnType("numeric(10,4)").HasComment("Mean RMSSE of the selected method on the test origins.");
        builder.Property(x => x.TestMase).HasColumnName("test_mase").HasColumnOrder(8).HasColumnType("numeric(10,4)").HasComment("Mean MASE on the test origins.");
        builder.Property(x => x.TestBias).HasColumnName("test_bias").HasColumnOrder(9).HasColumnType("numeric(10,4)").HasComment("Mean scaled bias on the test origins.");
        builder.Property(x => x.FallbackMethod).HasColumnName("fallback_method").HasColumnOrder(10)
            .HasComment("Best of the eight baselines on the validation origins: what the series serves when its class fails the gate on the served policy (ADR 0034 amendment 6).");
        builder.Property(x => x.SigmaChoice).HasColumnName("sigma_choice").HasColumnOrder(11).HasColumnType("numeric(12,4)")
            .HasComment("σ of the selected method: one-step-ahead RMSE on the validation origins, floored at the class median (STAGE_8_PLAN 5.1).");
        builder.Property(x => x.SigmaFallback).HasColumnName("sigma_fallback").HasColumnOrder(12).HasColumnType("numeric(12,4)")
            .HasComment("σ of the fallback baseline, likewise: used when the class fails the gate on the served policy.");
        builder.HasOne<MlModelVersion>().WithMany().HasForeignKey(x => x.ModelVersionId)
            .HasConstraintName("fk_backtest_series_model").OnDelete(DeleteBehavior.Cascade);
    }
}
