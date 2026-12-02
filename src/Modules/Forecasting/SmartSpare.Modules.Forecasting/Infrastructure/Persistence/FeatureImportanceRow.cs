using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// The permutation importance of one feature for a model version (STAGE_8_PLAN 15.3, PR 8f2b2): the rise of the validation RMSE
/// in units when the feature is shuffled, over the rows of the version's demand class.
/// </summary>
internal sealed class FeatureImportanceRow
{
    public int ModelVersionId { get; set; }

    public string Feature { get; set; } = null!;

    public int Rank { get; set; }

    public decimal RmseIncrease { get; set; }

    public decimal RmseIncreaseStd { get; set; }
}

/// <summary><c>forecast.feature_importance</c>; grants in <c>db/sql/forecasting/0014_feature_importance.sql</c>.</summary>
internal sealed class FeatureImportanceRowConfiguration : IEntityTypeConfiguration<FeatureImportanceRow>
{
    public void Configure(EntityTypeBuilder<FeatureImportanceRow> builder)
    {
        builder.ToTable("feature_importance", "forecast", t =>
            t.HasComment("Permutation feature importance of a model version on the validation rows of its demand class: RMSE rise when a feature is shuffled (STAGE_8_PLAN 15.3)."));
        builder.HasKey(x => new { x.ModelVersionId, x.Feature }).HasName("pk_feature_importance");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Model version.");
        builder.Property(x => x.Feature).HasColumnName("feature").HasColumnOrder(1).HasColumnType("character varying(40)").HasComment("Feature as the model reads it (a categorical feature is shuffled as a whole).");
        builder.Property(x => x.Rank).HasColumnName("rank").HasColumnOrder(2).HasColumnType("integer").HasComment("1 for the most important feature.");
        builder.Property(x => x.RmseIncrease).HasColumnName("rmse_increase").HasColumnOrder(3).HasColumnType("numeric(12,4)").HasComment("Mean rise of the validation RMSE in units over the seeded permutations.");
        builder.Property(x => x.RmseIncreaseStd).HasColumnName("rmse_increase_std").HasColumnOrder(4).HasColumnType("numeric(12,4)").HasComment("Standard deviation of the rise over the permutations.");
        builder.HasOne<MlModelVersion>().WithMany().HasForeignKey(x => x.ModelVersionId)
            .HasConstraintName("fk_feature_importance_model").OnDelete(DeleteBehavior.Cascade);
    }
}
