using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.supplier</c> on the shared master-data mechanism (PR 7k2, ADR 0025, 0030): the V016 columns with the
/// archive columns in place of <c>is_active</c>. Triggers, grants and the archive guard:
/// <c>db/sql/procurement/0007_suppliers_as_catalogue.sql</c>.
/// </summary>
internal sealed class SupplierConfiguration : IEntityTypeConfiguration<Supplier>
{
    public const string Table = "supplier";

    public void Configure(EntityTypeBuilder<Supplier> builder)
    {
        builder.ToTable(Table, "procurement", t =>
        {
            t.HasComment("OEM suppliers and distributors. Company data only; their contact persons are personal data in procurement.supplier_contact.");
            t.HasCheckConstraint("ck_supplier_country", "(country_code ~ '^[A-Z]{2}$'::text)");
            t.HasCheckConstraint("ck_supplier_currency", "(currency_code ~ '^[A-Z]{3}$'::text)");
            t.HasCheckConstraint("ck_supplier_email", "((order_email IS NULL) OR (order_email ~ '^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$'::citext))");
            t.HasCheckConstraint("ck_supplier_lead_time", "((default_lead_time_days >= 1) AND (default_lead_time_days <= 365))");
            t.HasArchiveCheck(Table);
        });

        builder.MapMasterRecord<Supplier, int>(Table, 20, "CLAAS-PL");
        builder.Property(x => x.Id).HasColumnType("integer");
        builder.Property(x => x.CountryCode).HasColumnName("country_code").HasColumnOrder(3).HasColumnType("character(2)");
        builder.Property(x => x.OrderEmail).HasColumnName("order_email").HasColumnOrder(4).HasColumnType("citext").HasComment("Shared order mailbox of the company (e.g. orders@...), not a personal address.");
        builder.Property(x => x.DefaultLeadTimeDays).HasColumnName("default_lead_time_days").HasColumnOrder(5).HasColumnType("smallint");
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnOrder(6).HasColumnType("character(3)").HasDefaultValueSql("'EUR'::bpchar")
            .HasComment("ISO 4217 default currency of the supplier's prices (ref.currency).");
        builder.HasIndex(x => x.Name, "uq_supplier_name").IsUnique().HasDatabaseName("uq_supplier_name");
    }
}
