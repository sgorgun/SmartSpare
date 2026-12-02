using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>A part's primary supplier and lead time as Forecasting copies them; written only through <c>forecast.apply_primary_suppliers</c>.</summary>
internal sealed class PrimarySupplierCopy
{
    public long PartId { get; set; }

    public int? SupplierId { get; set; }

    public short? LeadTimeDays { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public decimal? Moq { get; set; }

    public decimal? PackSize { get; set; }

    public decimal? UnitPrice { get; set; }

    public string? CurrencyCode { get; set; }
}

/// <summary>The default lead time as Forecasting copies it (one row); written only through <c>forecast.apply_lead_time_default</c>.</summary>
internal sealed class LeadTimeDefaultCopy
{
    public short Id { get; set; } = 1;

    public short DefaultLeadTimeDays { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// <c>forecast.primary_supplier_copy</c> (PR 7k3c2, ADR 0030 decision 4), fed by <c>PrimarySupplierChanged</c>. Grants and the
/// write function: <c>db/sql/forecasting/0005_lead_time_copies.sql</c>.
/// </summary>
internal sealed class PrimarySupplierCopyConfiguration : IEntityTypeConfiguration<PrimarySupplierCopy>
{
    public void Configure(EntityTypeBuilder<PrimarySupplierCopy> builder)
    {
        builder.ToTable("primary_supplier_copy", "forecast", t =>
        {
            t.HasComment("Read-only copy of each part's primary supplier and lead time in Procurement, fed by PrimarySupplierChanged. Written only by forecast.apply_primary_suppliers.");
            t.HasCheckConstraint("ck_primary_supplier_copy_lead_time", "((lead_time_days IS NULL) OR ((lead_time_days >= 1) AND (lead_time_days <= 365)))");
        });
        builder.HasKey(x => x.PartId).HasName("pk_primary_supplier_copy");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("Inventory part id; no cross-module FK.");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").HasColumnOrder(1).HasColumnType("integer").HasComment("Procurement supplier id of the primary supplier; NULL = none.");
        builder.Property(x => x.LeadTimeDays).HasColumnName("lead_time_days").HasColumnOrder(2).HasColumnType("smallint").HasComment("Lead time of the primary supplier in days; NULL = none (the default applies).");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the row; older events are ignored.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(4).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
        builder.Property(x => x.Moq).HasColumnName("moq").HasColumnOrder(5).HasColumnType("numeric(12,3)").HasComment("Minimum order quantity of the primary supplier (PR 8c2b); NULL = none or not yet stated.");
        builder.Property(x => x.PackSize).HasColumnName("pack_size").HasColumnOrder(6).HasColumnType("numeric(12,3)").HasComment("Pack size of the primary supplier (PR 8c2b); NULL = none or not yet stated.");
        builder.Property(x => x.UnitPrice).HasColumnName("unit_price").HasColumnOrder(7).HasColumnType("numeric(12,2)").HasComment("Price of the primary supplier in effect when the event was written, an estimate for the recommendation (PR 8c2b, ADR 0030); NULL = no price in effect.");
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnOrder(8).HasColumnType("character(3)").HasComment("Currency of unit_price (ISO 4217).");
    }
}

/// <summary><c>forecast.lead_time_default_copy</c> (PR 7k3c2, ADR 0030 decision 4), fed by <c>LeadTimeDefaultChanged</c>; one row.</summary>
internal sealed class LeadTimeDefaultCopyConfiguration : IEntityTypeConfiguration<LeadTimeDefaultCopy>
{
    public void Configure(EntityTypeBuilder<LeadTimeDefaultCopy> builder)
    {
        builder.ToTable("lead_time_default_copy", "forecast", t =>
        {
            t.HasComment("Read-only copy of Procurement's default lead time, fed by LeadTimeDefaultChanged. Written only by forecast.apply_lead_time_default.");
            t.HasCheckConstraint("ck_lead_time_default_copy_single", "(id = 1)");
            t.HasCheckConstraint("ck_lead_time_default_copy_days", "((default_lead_time_days >= 1) AND (default_lead_time_days <= 365))");
        });
        builder.HasKey(x => x.Id).HasName("pk_lead_time_default_copy");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Always 1: one default.");
        builder.Property(x => x.DefaultLeadTimeDays).HasColumnName("default_lead_time_days").HasColumnOrder(1).HasColumnType("smallint").HasComment("Default lead time in days.");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the row; older events are ignored.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
    }
}
