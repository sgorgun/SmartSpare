using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.lead_time_policy</c> (PR 7k3c2, ADR 0030 decision 4): one row with the default lead time. The seed row,
/// the audit and permission triggers: <c>db/sql/procurement/0010_lead_time_policy.sql</c>.
/// </summary>
internal sealed class LeadTimePolicyConfiguration : IEntityTypeConfiguration<LeadTimePolicy>
{
    public void Configure(EntityTypeBuilder<LeadTimePolicy> builder)
    {
        builder.ToTable("lead_time_policy", "procurement", t =>
        {
            t.HasComment("The default lead time of a part without a primary supplier (ADR 0030); exactly one row.");
            t.HasCheckConstraint("ck_lead_time_policy_single", "(id = 1)");
            t.HasCheckConstraint("ck_lead_time_policy_days", "((default_lead_time_days >= 1) AND (default_lead_time_days <= 365))");
        });
        builder.HasKey(x => x.Id).HasName("pk_lead_time_policy");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Always 1: one policy.");
        builder.Property(x => x.DefaultLeadTimeDays).HasColumnName("default_lead_time_days").HasColumnOrder(1).HasColumnType("smallint")
            .HasComment("Lead time in days of a part without a primary supplier (1 to 365).");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time of the last change (maintained by trigger).");
        builder.Property<uint>("xmin").IsRowVersion();
    }
}
