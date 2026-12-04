using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// The gate on the served policy of one class version (ADR 0034 amendment 6): the policy chosen on validation origins 1-4 and
/// scored on 5-6, written by the training; the benchmark, the decision and the standalone model's result are set by
/// <c>forecast.promote_policy</c>, the gate itself.
/// </summary>
internal sealed class PolicyGateRow
{
    public int ModelVersionId { get; set; }

    public int SeriesCount { get; set; }

    public decimal PolicyRmsse { get; set; }

    public decimal ServedShare { get; set; }

    public ForecastMethod? BenchmarkMethod { get; set; }

    public decimal? BenchmarkRmsse { get; set; }

    public bool? Passed { get; set; }

    public bool? ModelPassed { get; set; }
}

/// <summary><c>forecast.policy_gate</c>; grants and <c>forecast.promote_policy</c> in <c>db/sql/forecasting/0019_policy_gate.sql</c>.</summary>
internal sealed class PolicyGateConfiguration : IEntityTypeConfiguration<PolicyGateRow>
{
    public void Configure(EntityTypeBuilder<PolicyGateRow> builder)
    {
        builder.ToTable("policy_gate", "forecast", t =>
        {
            t.HasComment("The gate on the served per-series policy of a class version (ADR 0034 amendment 6): chosen on validation origins 1-4, judged on 5-6 against the best of the BA's five.");
            t.HasCheckConstraint("ck_policy_gate_series", "(series_count > 0)");
            t.HasCheckConstraint("ck_policy_gate_rmsse", "((policy_rmsse >= (0)::numeric) AND ((benchmark_rmsse IS NULL) OR (benchmark_rmsse >= (0)::numeric)))");
            t.HasCheckConstraint("ck_policy_gate_share", "((served_share >= (0)::numeric) AND (served_share <= (1)::numeric))");
            t.HasCheckConstraint("ck_policy_gate_decided", "((passed IS NULL) = (benchmark_rmsse IS NULL))");
        });
        builder.HasKey(x => x.ModelVersionId).HasName("pk_policy_gate");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(0).HasColumnType("integer").ValueGeneratedNever()
            .HasComment("The class version the gate decides.");
        builder.Property(x => x.SeriesCount).HasColumnName("series_count").HasColumnOrder(1).HasColumnType("integer")
            .HasComment("Series of the class scored on origins 5-6: the base of the policy's figure (two origins of 12 weeks each).");
        builder.Property(x => x.PolicyRmsse).HasColumnName("policy_rmsse").HasColumnOrder(2).HasColumnType("numeric(10,4)")
            .HasComment("Mean RMSSE on origins 5-6 of each series' method chosen on origins 1-4.");
        builder.Property(x => x.ServedShare).HasColumnName("served_share").HasColumnOrder(3).HasColumnType("numeric(5,4)")
            .HasComment("Share of the class's series whose method chosen on origins 1-6 uses the model (alone or in the TSB + model mean): served after a pass.");
        builder.Property(x => x.BenchmarkMethod).HasColumnName("benchmark_method").HasColumnOrder(4)
            .HasComment("The best of the BA's five on origins 5-6 (set by promote_policy).");
        builder.Property(x => x.BenchmarkRmsse).HasColumnName("benchmark_rmsse").HasColumnOrder(5).HasColumnType("numeric(10,4)")
            .HasComment("Its mean RMSSE on origins 5-6 (set by promote_policy).");
        builder.Property(x => x.Passed).HasColumnName("passed").HasColumnOrder(6).HasColumnType("boolean")
            .HasComment("TRUE when the policy is at least 10 % below the benchmark: the class serves each series' choice; else each series' best baseline.");
        builder.Property(x => x.ModelPassed).HasColumnName("model_passed").HasColumnOrder(7).HasColumnType("boolean")
            .HasComment("The standalone model's own gate on validation origins 1-6 (the rule of promote_model), information only.");
        builder.HasOne<MlModelVersion>().WithMany().HasForeignKey(x => x.ModelVersionId)
            .HasConstraintName("fk_policy_gate_model").OnDelete(DeleteBehavior.Cascade);
    }
}
