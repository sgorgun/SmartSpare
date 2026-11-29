using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Customers;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>fleet.customer</c> (V016) as the <see cref="Customer"/> catalogue record (PR 7l1b): the code stays in
/// <c>customer_code</c>, which views, reports and the demo data use, and the archive columns of the shared mechanism
/// replace <c>is_active</c> (one meaning, STAGE_7_PLAN 2.1). The name is personal data: column grants, the masked view,
/// the audit and permission triggers and the anonymisation are in <c>db/sql/fleet/0015_customers_as_catalogue.sql</c>.
/// </summary>
internal sealed class CustomerConfiguration : IEntityTypeConfiguration<Customer>
{
    public const string Table = "customer";

    public void Configure(EntityTypeBuilder<Customer> builder)
    {
        builder.ToTable(Table, "fleet", t =>
        {
            t.HasComment("Machine owner: a farm company or a private farmer. The name is personal data (masked without Fleet.Customer.ViewPersonalData, never audited or published, erased by fleet.anonymise_customer); the ERP id is stored only as an HMAC.");
            t.HasCheckConstraint("ck_customer_code", "((customer_code)::text ~ '^CUST-\\d{6}$'::text)");
            t.HasCheckConstraint("ck_customer_erp_ref_hash", "((erp_ref_hash IS NULL) OR (length(erp_ref_hash) = 32))");
            t.HasCheckConstraint("ck_customer_farm_size", "((farm_size_ha IS NULL) OR (farm_size_ha > (0)::numeric))");
            t.HasCheckConstraint("ck_customer_kind", "((kind)::text = ANY (ARRAY['company'::text, 'individual'::text]))");
            t.HasCheckConstraint("ck_customer_name", "(length(btrim((name)::text)) >= 1)");
            t.HasArchiveCheck(Table);
        });

        builder.HasKey(x => x.Id).HasName("pk_customer");
        builder.HasAlternateKey(x => x.Code).HasName("uq_customer_code");
        // uq_customer_erp_ref_hash (UNIQUE (erp_ref_hash)) is created in SQL: the column is nullable and EF alternate keys are required.

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.Code).HasColumnName("customer_code").HasColumnOrder(1).HasColumnType("character varying(12)")
            .HasComment("Pseudonymous business key, e.g. CUST-000007; never changes after creation.");
        builder.Property(x => x.ErpRefHash).HasColumnName("erp_ref_hash").HasColumnOrder(2).HasColumnType("bytea").HasComment("HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id. Erased by anonymisation.");
        builder.Property(x => x.RegionWarehouseId).HasColumnName("region_warehouse_id").HasColumnOrder(3).HasColumnType("smallint").HasComment("Reference to inventory.warehouse.");
        builder.Property(x => x.FarmSizeHa).HasColumnName("farm_size_ha").HasColumnOrder(4).HasColumnType("numeric(8,1)");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the record was created.").ValueGeneratedOnAdd();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(7).HasColumnType("character varying(200)")
            .HasComment("Name of the farm or the farmer: personal data. Masked without Fleet.Customer.ViewPersonalData, left out of the audit trail; 'Anonymised Customer' after anonymisation.");
        builder.Property(x => x.Kind).HasColumnName("kind").HasColumnOrder(8).HasColumnType("character varying(10)")
            .HasConversion(k => k == CustomerKind.Individual ? "individual" : "company", v => v == "individual" ? CustomerKind.Individual : CustomerKind.Company)
            .HasDefaultValueSql("'company'::character varying").ValueGeneratedNever().HasComment("company or individual (a private farmer).");
        builder.Property(x => x.AnonymisedAt).HasColumnName("anonymised_at").HasColumnOrder(9).HasColumnType("timestamp with time zone")
            .HasComment("When fleet.anonymise_customer erased the personal data; an anonymised customer is never changed again (SS503).");
        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(10).HasColumnType("boolean")
            .HasDefaultValueSql("false").ValueGeneratedNever().HasComment("Archived instead of deleted: kept on history, cannot be chosen (SS500).");
        builder.Property(x => x.ArchivedAt).HasColumnName("archived_at").HasColumnOrder(11).HasColumnType("timestamp with time zone");
        builder.Property(x => x.ArchivedBy).HasColumnName("archived_by").HasColumnOrder(12).HasColumnType("uuid")
            .HasComment("User who archived the record (iam.app_user).");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(13).HasColumnType("timestamp with time zone")
            .HasDefaultValueSql("now()").ValueGeneratedOnAdd().HasComment("Time of the last change (maintained by trigger).");
        builder.Property<uint>("xmin").IsRowVersion();
        // fk_customer_region_warehouse -> inventory.warehouse removed: cross-module FK (ADR 0011, MODULE_MAPPING section 2).

        builder.HasIndex(x => x.RegionWarehouseId).HasDatabaseName("ix_customer_region_warehouse");
        builder.HasIndex(x => x.Code).HasDatabaseName("ix_customer_code_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => x.Name).HasDatabaseName("ix_customer_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.Ignore(x => x.DomainEvents);
    }
}
