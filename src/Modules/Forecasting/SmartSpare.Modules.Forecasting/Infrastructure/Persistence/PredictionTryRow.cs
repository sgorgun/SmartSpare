using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One call of "try a series" (8g2d, STAGE_8_PLAN 15.36): who, when, how many weeks, the demand class and the method served,
/// and whether the model's forecast was shown for comparison; never the series itself. Written only through
/// <c>forecast.record_prediction_try</c>, the database twin of <c>Forecasting.Prediction.Try</c>; kept 90 days.
/// </summary>
internal sealed class PredictionTryRow
{
    public long Id { get; set; }

    public Guid UserId { get; set; }

    public DateTimeOffset TriedAt { get; set; }

    public short Weeks { get; set; }

    public string DemandClassCode { get; set; } = null!;

    public ForecastMethod Method { get; set; }

    public bool ModelCompared { get; set; }
}

/// <summary><c>forecast.prediction_try</c>; the functions and grants in <c>db/sql/forecasting/0023_prediction_try.sql</c>.</summary>
internal sealed class PredictionTryConfiguration : IEntityTypeConfiguration<PredictionTryRow>
{
    public void Configure(EntityTypeBuilder<PredictionTryRow> builder)
    {
        builder.ToTable("prediction_try", "forecast", t =>
        {
            t.HasComment("One row per call of POST /api/v1/forecasting/predictions (8g2d): who, when, the number of weeks, the class and the method served; never the series. Written only by forecast.record_prediction_try; rows older than 90 days are purged by the forecast run.");
            t.HasCheckConstraint("ck_prediction_try_weeks", "((weeks >= 1) AND (weeks <= 260))");
            t.HasCheckConstraint("ck_prediction_try_class",
                "((demand_class_code)::text = ANY (ARRAY['SMOOTH'::text, 'ERRATIC'::text, 'INTERMITTENT'::text, 'LUMPY'::text]))");
        });
        builder.HasKey(x => x.Id).HasName("pk_prediction_try");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.UserId).HasColumnName("user_id").HasColumnOrder(1).HasColumnType("uuid").HasComment("The user who tried the series (iam.app_user); no cross-module FK.");
        builder.Property(x => x.TriedAt).HasColumnName("tried_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the call.");
        builder.Property(x => x.Weeks).HasColumnName("weeks").HasColumnOrder(3).HasColumnType("smallint").HasComment("Number of weeks of history sent (1 to 260).");
        builder.Property(x => x.DemandClassCode).HasColumnName("demand_class_code").HasColumnOrder(4).HasColumnType("character varying(20)").HasComment("Demand class of the series (SBC: SMOOTH, ERRATIC, INTERMITTENT, LUMPY).");
        builder.Property(x => x.Method).HasColumnName("method").HasColumnOrder(5).HasComment("The method that served the forecast.");
        builder.Property(x => x.ModelCompared).HasColumnName("model_compared").HasColumnOrder(6).HasComment("Whether the model's forecast was shown beside it for comparison.");
        builder.HasIndex(x => x.TriedAt).HasDatabaseName("ix_prediction_try_tried_at");
    }
}
