using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.supplier_price</c> as an append-only price history (ADR 0030, PR 7k1): unique per supplier-part and
/// <c>valid_from</c>. The immutability trigger, <c>procurement.price_at</c> and the currency foreign key:
/// <c>db/sql/procurement/0006_price_history.sql</c>.
/// </summary>
internal sealed class SupplierPriceConfiguration : IEntityTypeConfiguration<SupplierPrice>
{
    public void Configure(EntityTypeBuilder<SupplierPrice> builder)
    {
        builder.ToTable("supplier_price", "procurement", t =>
        {
            t.HasComment("Supplier purchase price history, append-only: the price at a date is the row with the latest valid_from on or before it (ADR 0030).");
            t.HasCheckConstraint("ck_supplier_price_amount", "(unit_price > (0)::numeric)");
        });

        builder.HasKey(x => x.Id).HasName("pk_supplier_price");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.SupplierPartId).HasColumnName("supplier_part_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("Reference to procurement.supplier_part.");
        builder.Property(x => x.ValidFrom).HasColumnName("valid_from").HasColumnOrder(2).HasColumnType("date").HasComment("First day the price applies; it applies until a row with a later valid_from.");
        builder.Property(x => x.UnitPrice).HasColumnName("unit_price").HasColumnOrder(3).HasColumnType("numeric(12,2)");
        builder.Property(x => x.CurrencyCode).HasColumnName("currency_code").HasColumnOrder(4).HasColumnType("character(3)").HasComment("ISO 4217 currency of the price (ref.currency); no conversion.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasColumnOrder(6).HasColumnType("uuid").HasComment("User who entered the price (iam.app_user).");

        builder.HasIndex(x => new { x.SupplierPartId, x.ValidFrom }).IsUnique().HasDatabaseName("uq_supplier_price_from");

        builder.HasOne<SupplierPart>().WithMany()
            .HasForeignKey(x => x.SupplierPartId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_supplier_price_supplier_part").OnDelete(DeleteBehavior.Cascade);
    }
}
