using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// The 80 % interval's calibration of one class version (STAGE_8_PLAN 5.1): the 10 % and 90 % quantiles of the backtest errors
/// (forecast - actual) of the served methods on the validation origins, per serving policy and horizon band.
/// </summary>
internal sealed class IntervalCalibrationRow
{
    public const string Choice = "choice";
    public const string Fallback = "fallback";

    public int ModelVersionId { get; set; }

    public string Policy { get; set; } = null!;

    public short Band { get; set; }

    public decimal LowerError { get; set; }

    public decimal UpperError { get; set; }
}

/// <summary><c>forecast.interval_calibration</c>; grants in <c>db/sql/forecasting/0020_forecast_run.sql</c>.</summary>
internal sealed class IntervalCalibrationConfiguration : IEntityTypeConfiguration<IntervalCalibrationRow>
{
    public void Configure(EntityTypeBuilder<IntervalCalibrationRow> builder)
    {
        builder.ToTable("interval_calibration", "forecast", t =>
        {
            t.HasComment("Error quantiles of the served methods per class version, serving policy and horizon band: the 80 % interval of a forecast run (STAGE_8_PLAN 5.1).");
            t.HasCheckConstraint("ck_interval_calibration_policy", "((policy)::text = ANY (ARRAY['choice'::text, 'fallback'::text]))");
            t.HasCheckConstraint("ck_interval_calibration_band", "((band >= 1) AND (band <= 3))");
            t.HasCheckConstraint("ck_interval_calibration_order", "(lower_error <= upper_error)");
        });
        builder.HasKey(x => new { x.ModelVersionId, x.Policy, x.Band }).HasName("pk_interval_calibration");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(0).HasColumnType("integer").HasComment("The class version.");
        builder.Property(x => x.Policy).HasColumnName("policy").HasColumnOrder(1).HasColumnType("character varying(8)")
            .HasComment("choice = each series' selected method (a class that passed the gate); fallback = each series' best baseline.");
        builder.Property(x => x.Band).HasColumnName("band").HasColumnOrder(2).HasColumnType("smallint").HasComment("Horizon band: 1 = weeks 1-4, 2 = 5-8, 3 = 9-12.");
        builder.Property(x => x.LowerError).HasColumnName("lower_error").HasColumnOrder(3).HasColumnType("numeric(12,4)").HasComment("10 % quantile of forecast - actual.");
        builder.Property(x => x.UpperError).HasColumnName("upper_error").HasColumnOrder(4).HasColumnType("numeric(12,4)").HasComment("90 % quantile of forecast - actual.");
        builder.HasOne<MlModelVersion>().WithMany().HasForeignKey(x => x.ModelVersionId)
            .HasConstraintName("fk_interval_calibration_model").OnDelete(DeleteBehavior.Cascade);
    }
}
