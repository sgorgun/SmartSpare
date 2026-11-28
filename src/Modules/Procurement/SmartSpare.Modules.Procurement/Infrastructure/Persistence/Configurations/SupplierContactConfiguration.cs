using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.supplier_contact</c> (ADR 0030 decision 7): the contact persons of a supplier, personal data. The audit
/// trigger leaves out the personal columns; <c>procurement.anonymise_supplier_contact</c> erases them. SQL:
/// <c>db/sql/procurement/0007_suppliers_as_catalogue.sql</c>.
/// </summary>
internal sealed class SupplierContactConfiguration : IEntityTypeConfiguration<SupplierContact>
{
    public void Configure(EntityTypeBuilder<SupplierContact> builder)
    {
        builder.ToTable("supplier_contact", "procurement", t =>
        {
            t.HasComment("Contact persons of suppliers. PERSONAL DATA (GDPR): left out of the audit trail, erased by procurement.anonymise_supplier_contact.");
            t.HasCheckConstraint("ck_supplier_contact_email", "((email IS NULL) OR (email ~ '^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$'::citext))");
        });

        builder.HasKey(x => x.Id).HasName("pk_supplier_contact");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").HasColumnOrder(1).HasColumnType("integer").HasComment("Reference to procurement.supplier.");
        builder.Property(x => x.FullName).HasColumnName("full_name").HasColumnOrder(2).HasColumnType("character varying(150)").HasComment("PERSONAL DATA (GDPR). Name of the contact person.");
        builder.Property(x => x.JobTitle).HasColumnName("job_title").HasColumnOrder(3).HasColumnType("character varying(100)").HasComment("PERSONAL DATA (GDPR). Job title.");
        builder.Property(x => x.Email).HasColumnName("email").HasColumnOrder(4).HasColumnType("citext").HasComment("PERSONAL DATA (GDPR). Personal business e-mail.");
        builder.Property(x => x.Phone).HasColumnName("phone").HasColumnOrder(5).HasColumnType("character varying(30)").HasComment("PERSONAL DATA (GDPR). Phone number.");
        builder.Property(x => x.Note).HasColumnName("note").HasColumnOrder(6).HasColumnType("character varying(500)").HasComment("PERSONAL DATA (GDPR). Free note about the contact.");
        builder.Property(x => x.AnonymisedAt).HasColumnName("anonymised_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasComment("Set by procurement.anonymise_supplier_contact (GDPR Art. 17).");
        builder.Property<DateTimeOffset>("created_at").HasColumnName("created_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        builder.Property<DateTimeOffset>("updated_at").HasColumnName("updated_at").HasColumnOrder(9).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_supplier_contact_supplier").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.SupplierId).HasDatabaseName("ix_supplier_contact_supplier");
    }
}
