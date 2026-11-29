using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Machines;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>fleet.machine_model</c> (V016) as the <see cref="MachineModel"/> catalogue record (PR 7l2a): the new <c>code</c>,
/// the name in <c>model_name</c> (which views and read models use), and the archive columns of the shared mechanism.
/// Triggers, grants and the archive guard: <c>db/sql/fleet/0017_machine_models_as_catalogue.sql</c>.
/// </summary>
internal sealed class MachineModelConfiguration : IEntityTypeConfiguration<MachineModel>
{
    public const string Table = "machine_model";

    public void Configure(EntityTypeBuilder<MachineModel> builder)
    {
        builder.ToTable(Table, "fleet", t =>
        {
            t.HasComment("Machine model, e.g. CLAAS Lexion 8900 (code CL-LEX-8900); a catalogue of the shared master-data mechanism.");
            t.HasCheckConstraint("ck_machine_model_code", "((code)::text ~ '^[A-Z0-9-]{2,20}$'::text)");
            t.HasArchiveCheck(Table);
        });

        builder.HasKey(x => x.Id).HasName("pk_machine_model");
        // A unique index, not an alternate key: EF never changes key properties, and a model may be renamed or move brand.
        builder.HasIndex(x => new { x.BrandId, x.Name }, "uq_machine_model_brand_name").IsUnique().HasDatabaseName("uq_machine_model_brand_name");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("integer").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.BrandId).HasColumnName("brand_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory brand id (catalog.brand.id); no cross-module FK, the name comes from fleet.brand_snapshot.");
        builder.Property(x => x.MachineTypeId).HasColumnName("machine_type_id").HasColumnOrder(2).HasColumnType("smallint").HasComment("Reference to ref.machine_type.");
        builder.Property(x => x.Name).HasColumnName("model_name").HasColumnOrder(3).HasColumnType("character varying(80)").HasComment("Model name, e.g. Lexion 8900; unique per brand.");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(4).HasColumnType("character varying(20)")
            .HasComment("Business key, e.g. CL-LEX-8900; fixed after creation except for an administrator.");
        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(5).HasColumnType("boolean")
            .HasDefaultValueSql("false").ValueGeneratedNever().HasComment("Archived instead of deleted: kept on machines, cannot be chosen (SS500).");
        builder.Property(x => x.ArchivedAt).HasColumnName("archived_at").HasColumnOrder(6).HasColumnType("timestamp with time zone");
        builder.Property(x => x.ArchivedBy).HasColumnName("archived_by").HasColumnOrder(7).HasColumnType("uuid").HasComment("User who archived the record (iam.app_user).");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(9).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd()
            .HasComment("Time of the last change (maintained by trigger).");
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<RefMachineType>().WithMany()
            .HasForeignKey(x => x.MachineTypeId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_machine_model_type").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.MachineTypeId).HasDatabaseName("ix_machine_model_type");
        builder.HasIndex(x => x.Code, "uq_machine_model_code").IsUnique().HasDatabaseName("uq_machine_model_code");
        builder.HasIndex(x => x.Code, "ix_machine_model_code_trgm").HasDatabaseName("ix_machine_model_code_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => x.Name, "ix_machine_model_name_trgm").HasDatabaseName("ix_machine_model_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.Ignore(x => x.DomainEvents);
    }
}
