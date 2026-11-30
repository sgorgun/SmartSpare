using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Domain.Maintenance;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>fleet.service_work</c> and its standard kit <c>fleet.service_work_part</c> (PR 7m1, STAGE_7_PLAN 3.5). The kit is an
/// owned collection, so the shared catalogue mechanism loads it with the work and replaces it in the same save.
/// Triggers, grants and the archive guard: <c>db/sql/fleet/0020_service_works.sql</c>.
/// </summary>
internal sealed class ServiceWorkConfiguration : IEntityTypeConfiguration<ServiceWork>
{
    public const string Table = "service_work";

    public const string KitTable = "service_work_part";

    public void Configure(EntityTypeBuilder<ServiceWork> builder)
    {
        builder.ToTable(Table, "fleet", t =>
        {
            t.HasComment("Service work: an operation of a maintenance plan or a repair with norm hours and a standard kit; a catalogue of the shared master-data mechanism.");
            t.HasCheckConstraint("ck_service_work_code", "((code)::text ~ '^[A-Z0-9-]{2,20}$'::text)");
            t.HasCheckConstraint("ck_service_work_norm_hours", "((norm_hours > (0)::numeric) AND (norm_hours <= 999.99))");
            t.HasCheckConstraint("ck_service_work_model_or_brand", "((model_id IS NULL) OR (brand_id IS NULL))");
            t.HasArchiveCheck(Table);
        });

        builder.HasKey(x => x.Id).HasName("pk_service_work");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("integer").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(1).HasColumnType("character varying(20)")
            .HasComment("Operation code, e.g. ENG-OIL; fixed after creation except for an administrator.");
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).HasColumnType("character varying(120)").HasComment("Name, e.g. Engine oil and filter change.");
        builder.Property(x => x.NormHours).HasColumnName("norm_hours").HasColumnOrder(3).HasColumnType("numeric(5,2)").HasComment("Norm hours of a mechanic.");
        builder.Property(x => x.ModelId).HasColumnName("model_id").HasColumnOrder(4).HasColumnType("integer").HasComment("Machine model it applies to (fleet.machine_model), or NULL.");
        builder.Property(x => x.BrandId).HasColumnName("brand_id").HasColumnOrder(5).HasColumnType("smallint")
            .HasComment("Brand it applies to (Inventory brand id, named by fleet.brand_snapshot), or NULL; both NULL = any machine.");
        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(6).HasColumnType("boolean")
            .HasDefaultValueSql("false").ValueGeneratedNever().HasComment("Archived instead of deleted: kept on plans and orders, cannot be chosen (SS500).");
        builder.Property(x => x.ArchivedAt).HasColumnName("archived_at").HasColumnOrder(7).HasColumnType("timestamp with time zone");
        builder.Property(x => x.ArchivedBy).HasColumnName("archived_by").HasColumnOrder(8).HasColumnType("uuid").HasComment("User who archived the record (iam.app_user).");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(9).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(10).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd()
            .HasComment("Time of the last change (maintained by trigger).");
        builder.Property(x => x.NormHoursReview).HasColumnName("norm_hours_review").HasColumnOrder(11).HasColumnType("boolean").HasDefaultValueSql("false")
            .ValueGeneratedNever().HasComment("TRUE: the norm hours are a placeholder from the 7m2 data migration and need review; any save clears it.");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<MachineModel>().WithMany()
            .HasForeignKey(x => x.ModelId)
            .HasConstraintName("fk_service_work_model").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.Code, "uq_service_work_code").IsUnique().HasDatabaseName("uq_service_work_code");
        builder.HasIndex(x => x.ModelId).HasDatabaseName("ix_service_work_model");
        builder.HasIndex(x => x.Code, "ix_service_work_code_trgm").HasDatabaseName("ix_service_work_code_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => x.Name, "ix_service_work_name_trgm").HasDatabaseName("ix_service_work_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");

        builder.OwnsMany(x => x.Parts, kit =>
        {
            kit.ToTable(KitTable, "fleet", t =>
            {
                t.HasComment("Standard kit of a service work: one row per part with its quantity.");
                t.HasCheckConstraint("ck_service_work_part_qty", "(quantity > (0)::numeric)");
            });
            kit.WithOwner().HasForeignKey("ServiceWorkId").HasConstraintName("fk_service_work_part_work");
            kit.Property<int>("ServiceWorkId").HasColumnName("service_work_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Reference to fleet.service_work.");
            kit.Property(p => p.PartId).HasColumnName("part_id").HasColumnOrder(1).HasColumnType("bigint").ValueGeneratedNever().HasComment("Inventory part id, from fleet.part_snapshot.");
            kit.Property(p => p.Quantity).HasColumnName("quantity").HasColumnOrder(2).HasColumnType("numeric(12,3)").HasComment("Quantity of the part in the standard kit.");
            kit.HasKey("ServiceWorkId", nameof(ServiceWorkPart.PartId)).HasName("pk_service_work_part");
            // No FK to fleet.part_snapshot (PR 7m2, STAGE_7_PLAN 12.1): SQL writers fill kits before the copy (the demo data,
            // test setups, the plan kit view), and the copy may lag the catalogue between services. The active-part trigger
            // checks the copy when it has the part.
            kit.HasIndex(p => p.PartId).HasDatabaseName("ix_service_work_part_part");
        });
        builder.Navigation(x => x.Parts).UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.Ignore(x => x.DomainEvents);
    }
}
