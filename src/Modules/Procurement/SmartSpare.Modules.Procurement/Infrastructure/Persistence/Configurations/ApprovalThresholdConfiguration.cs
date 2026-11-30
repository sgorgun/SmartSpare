using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.approval_threshold</c> (STAGE_7_PLAN 14.12, PR 7o1a): one approval threshold per currency. The seed row,
/// the currency foreign key, the audit and permission triggers: <c>db/sql/procurement/0014_warehouse_copy_and_thresholds.sql</c>.
/// </summary>
internal sealed class ApprovalThresholdConfiguration : IEntityTypeConfiguration<ApprovalThreshold>
{
    public void Configure(EntityTypeBuilder<ApprovalThreshold> builder)
    {
        builder.ToTable("approval_threshold", "procurement", t =>
        {
            t.HasComment("The approval threshold of a purchase order per currency (no FX): above it an order needs approval; a currency without a row always does.");
            t.HasCheckConstraint("ck_approval_threshold_amount", "(amount > (0)::numeric)");
            t.HasCheckConstraint("ck_approval_threshold_currency", "(currency_code ~ '^[A-Z]{3}$'::text)");
        });
        builder.HasKey(x => x.Id).HasName("pk_approval_threshold");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").UseIdentityByDefaultColumn()
            .HasComment("Surrogate primary key (the audit trail names the record by it).");
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnOrder(1).HasColumnType("character(3)")
            .HasComment("ISO 4217 currency (ref.currency); one threshold per currency.");
        builder.HasIndex(x => x.CurrencyCode).IsUnique().HasDatabaseName("uq_approval_threshold_currency");
        builder.Property(x => x.Amount).HasColumnName("amount").HasColumnOrder(2).HasColumnType("numeric(14,2)")
            .HasComment("Orders with a total above this amount need approval by someone other than their author.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time of the last change (maintained by trigger).");
        builder.Property<uint>("xmin").IsRowVersion();
    }
}
