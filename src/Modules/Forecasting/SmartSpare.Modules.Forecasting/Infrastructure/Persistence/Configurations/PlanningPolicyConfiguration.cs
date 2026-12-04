using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Forecasting.Domain.Planning;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>forecast.planning_policy</c> (STAGE_8_PLAN 5.1, PR 8g2a): one row. The seed row, the grants and the audit and permission
/// triggers: <c>db/sql/forecasting/0018_planning_policy.sql</c>.
/// </summary>
internal sealed class PlanningPolicyConfiguration : IEntityTypeConfiguration<PlanningPolicy>
{
    public void Configure(EntityTypeBuilder<PlanningPolicy> builder)
    {
        builder.ToTable("planning_policy", "forecast", t =>
        {
            t.HasComment("The planning policy of the forecast runs (one row): the service level, the review period and the horizon.");
            t.HasCheckConstraint("ck_planning_policy_single_row", "(id = 1)");
            t.HasCheckConstraint("ck_planning_policy_service_level", "((service_level >= 0.800) AND (service_level <= 0.999))");
            t.HasCheckConstraint("ck_planning_policy_review_weeks", "((review_weeks >= 1) AND (review_weeks <= 4))");
            t.HasCheckConstraint("ck_planning_policy_horizon_weeks", "((horizon_weeks >= 4) AND (horizon_weeks <= 12))");
        });
        builder.HasKey(x => x.Id).HasName("pk_planning_policy");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever()
            .HasComment("Always 1: the table holds the one policy (the audit trail names the record by it).");
        builder.Property(x => x.ServiceLevel).HasColumnName("service_level").HasColumnOrder(1).HasColumnType("numeric(4,3)")
            .HasComment("Target cycle service level (0.800-0.999): the probability of no stock-out within a cover period; z follows from it.");
        builder.Property(x => x.ReviewWeeks).HasColumnName("review_weeks").HasColumnOrder(2).HasColumnType("smallint")
            .HasComment("Review period R in weeks: the time until the next forecast run, covered by the order-up-to level.");
        builder.Property(x => x.HorizonWeeks).HasColumnName("horizon_weeks").HasColumnOrder(3).HasColumnType("smallint")
            .HasComment("Forecast horizon of a run in weeks (4-12).");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(4).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time of the last change (maintained by trigger).");
        builder.Ignore(x => x.Z);
        builder.Property<uint>("xmin").IsRowVersion();
    }
}
