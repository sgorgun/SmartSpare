using Microsoft.EntityFrameworkCore;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Fleet.Domain.Customers;
using SmartSpare.Modules.Fleet.Domain.Machines;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>fleet.machine</c> mapped onto the <see cref="Machine"/> aggregate and catalogue record (names, types, constraints and
/// comments of V016 unchanged; ADR 0013; PR 7l2b): the code is <c>vin</c>, the name (model and year) and the fleet label
/// are new, and the archive columns stay in step with the status (archived = decommissioned). Triggers, grants and the
/// archive guard: <c>db/sql/fleet/0018_machines_as_catalogue.sql</c>.
/// </summary>
internal sealed class MachineConfiguration : IEntityTypeConfiguration<Machine>
{
    public const string Table = "machine";

    public void Configure(EntityTypeBuilder<Machine> builder)
    {
        builder.ToTable(Table, "fleet", t =>
        {
            t.HasComment("Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger; archived = decommissioned.");
            t.HasCheckConstraint("ck_machine_commissioned", "((commissioned_on IS NULL) OR (EXTRACT(year FROM commissioned_on) >= (manufacture_year)::numeric))");
            t.HasCheckConstraint("ck_machine_engine_hours", "((current_engine_hours >= (0)::numeric) AND (current_engine_hours <= (100000)::numeric))");
            t.HasCheckConstraint("ck_machine_vin", "((vin)::text ~ '^[A-Z0-9]{8,20}$'::text)");
            t.HasCheckConstraint("ck_machine_year", "((manufacture_year >= 1950) AND (manufacture_year <= 2100))");
            t.HasCheckConstraint("ck_machine_archived_decommissioned", "(is_archived = (status = 'decommissioned'::fleet.machine_status))");
            t.HasCheckConstraint("ck_machine_fleet_label", "((fleet_label IS NULL) OR (length(btrim((fleet_label)::text)) >= 1))");
            t.HasArchiveCheck(Table);
        });

        builder.HasKey(x => x.Id).HasName("pk_machine");
        builder.HasAlternateKey(x => x.Code).HasName("uq_machine_vin");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.Code).HasColumnName("vin").HasColumnOrder(1).HasColumnType("character varying(20)").HasComment("Vehicle / product identification number (unique).");
        builder.Property(x => x.ModelId).HasColumnName("model_id").HasColumnOrder(2).HasColumnType("integer").HasComment("Reference to fleet.machine_model.");
        builder.Property(x => x.CustomerId).HasColumnName("customer_id").HasColumnOrder(3).HasColumnType("bigint").HasComment("Reference to fleet.customer.");
        builder.Property(x => x.OperatingConditionId).HasColumnName("operating_condition_id").HasColumnOrder(4).HasColumnType("smallint").HasComment("Operating condition that shortens OEM intervals (F5).");
        builder.Property(x => x.HomeWarehouseId).HasColumnName("home_warehouse_id").HasColumnOrder(5).HasColumnType("smallint").HasComment("Nearest depot where service kits are reserved.");
        builder.Property(x => x.ManufactureYear).HasColumnName("manufacture_year").HasColumnOrder(6).HasColumnType("smallint");
        builder.Property(x => x.CurrentEngineHours).HasColumnName("current_engine_hours").HasColumnOrder(7).HasColumnType("numeric(8,1)").HasDefaultValueSql("0").HasComment("Latest odometer value; maintained by the reading trigger.");
        builder.Property(x => x.EngineHoursReadAt).HasColumnName("engine_hours_read_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasComment("Time of the engine hours read event.");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnOrder(9).HasDefaultValueSql("'active'::fleet.machine_status").HasComment("active, inactive (idle, e.g. out of season) or decommissioned (= archived).").ValueGeneratedNever();
        builder.Property(x => x.CommissionedOn).HasColumnName("commissioned_on").HasColumnOrder(10).HasColumnType("date");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(11).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the record was created.").ValueGeneratedOnAdd();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(12).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change (maintained by trigger).").ValueGeneratedOnAdd();
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(13).HasColumnType("character varying(200)")
            .HasComment("Model name and year, e.g. Lexion 8700 (2022); set by the database, never by a client.");
        builder.Property(x => x.FleetLabel).HasColumnName("fleet_label").HasColumnOrder(14).HasColumnType("character varying(40)")
            .HasComment("The customer's own name for the machine, e.g. Combine #2; unique per customer when set; shown instead of the name.");
        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(15).HasColumnType("boolean")
            .HasDefaultValueSql("false").ValueGeneratedNever().HasComment("Archived = decommissioned (ck_machine_archived_decommissioned).");
        builder.Property(x => x.ArchivedAt).HasColumnName("archived_at").HasColumnOrder(16).HasColumnType("timestamp with time zone");
        builder.Property(x => x.ArchivedBy).HasColumnName("archived_by").HasColumnOrder(17).HasColumnType("uuid").HasComment("User who archived the record (iam.app_user).");
        // fk_machine_home_wh -> inventory.warehouse removed: cross-module FK (ADR 0011, MODULE_MAPPING section 2).

        builder.HasOne<RefOperatingCondition>().WithMany()
            .HasForeignKey(x => x.OperatingConditionId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_machine_condition").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<Customer>().WithMany()
            .HasForeignKey(x => x.CustomerId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_machine_customer").OnDelete(DeleteBehavior.NoAction);
        builder.HasOne<MachineModel>().WithMany()
            .HasForeignKey(x => x.ModelId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_machine_model").OnDelete(DeleteBehavior.NoAction);

        // PostgreSQL's xmin system column as the concurrency token (no DDL; STAGE_3_PLAN section 7).
        builder.Property<uint>("xmin").IsRowVersion();
        builder.Ignore(x => x.DomainEvents);
        builder.Ignore(x => x.Vin);
        builder.Ignore(x => x.InService);

        builder.HasIndex(x => x.OperatingConditionId).HasDatabaseName("ix_machine_condition");
        builder.HasIndex(x => x.CustomerId).HasDatabaseName("ix_machine_customer");
        builder.HasIndex(x => x.HomeWarehouseId).HasDatabaseName("ix_machine_home_wh_active").HasFilter("(status = 'active'::fleet.machine_status)");
        builder.HasIndex(x => x.ModelId).HasDatabaseName("ix_machine_model");
        builder.HasIndex(x => x.Code).HasDatabaseName("ix_machine_vin_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => x.Name, "ix_machine_name_trgm").HasDatabaseName("ix_machine_name_trgm").HasMethod("gin").HasOperators("gin_trgm_ops");
        builder.HasIndex(x => new { x.CustomerId, x.FleetLabel }, "uq_machine_customer_fleet_label").IsUnique()
            .HasDatabaseName("uq_machine_customer_fleet_label").HasFilter("(fleet_label IS NOT NULL)");
    }
}
