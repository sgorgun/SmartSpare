using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence;

/// <summary>An Inventory part as Procurement copies it (ADR 0030); written only through <c>procurement.apply_parts</c>.</summary>
internal sealed class PartSnapshot
{
    public long PartId { get; set; }

    public string BrandCode { get; set; } = null!;

    public string OemPartNumber { get; set; } = null!;

    public string Description { get; set; } = null!;

    public bool IsActive { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>An Identity employee as Procurement copies it (ADR 0029 amendment 2); written only through <c>procurement.apply_employees</c>.</summary>
internal sealed class EmployeeSnapshot
{
    public Guid EmployeeId { get; set; }

    public string Code { get; set; } = null!;

    public string DisplayName { get; set; } = null!;

    public bool IsActive { get; set; }

    public Guid? AccountId { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// <c>procurement.part_snapshot</c>: Procurement's read-only copy of Inventory's parts, for part suppliers and the
/// supplier archive guard (primary supplier of an active part). Grants and the write function:
/// <c>db/sql/procurement/0007_suppliers_as_catalogue.sql</c>.
/// </summary>
internal sealed class PartSnapshotConfiguration : IEntityTypeConfiguration<PartSnapshot>
{
    public void Configure(EntityTypeBuilder<PartSnapshot> builder)
    {
        builder.ToTable("part_snapshot", "procurement", t =>
            t.HasComment("Read-only copy of the Inventory parts, fed by PartCatalogChanged. Written only by procurement.apply_parts."));
        builder.HasKey(x => x.PartId).HasName("pk_part_snapshot");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("Inventory part id (catalog.part.id); no cross-module FK.");
        builder.Property(x => x.BrandCode).HasColumnName("brand_code").HasColumnOrder(1).HasColumnType("character varying(10)").HasComment("Brand code, copied as text.");
        builder.Property(x => x.OemPartNumber).HasColumnName("oem_part_number").HasColumnOrder(2).HasColumnType("character varying(40)").HasComment("OEM part number.");
        builder.Property(x => x.Description).HasColumnName("description").HasColumnOrder(3).HasColumnType("character varying(300)").HasComment("Part description.");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnOrder(4).HasColumnType("boolean").HasComment("FALSE = archived in the catalogue.");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the row; older events are ignored.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
    }
}

/// <summary>
/// <c>procurement.employee_snapshot</c>: Procurement's read-only copy of Identity's employees, for the names in record
/// history and responsible assignments. Grants and the write function: <c>db/sql/procurement/0007_suppliers_as_catalogue.sql</c>.
/// </summary>
internal sealed class EmployeeSnapshotConfiguration : IEntityTypeConfiguration<EmployeeSnapshot>
{
    public void Configure(EntityTypeBuilder<EmployeeSnapshot> builder)
    {
        builder.ToTable("employee_snapshot", "procurement", t =>
            t.HasComment("Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by procurement.apply_employees. Holds a display name (personal data, anonymised with the employee)."));
        builder.HasKey(x => x.EmployeeId).HasName("pk_employee_snapshot");
        builder.Property(x => x.EmployeeId).HasColumnName("employee_id").HasColumnOrder(0).HasColumnType("uuid").ValueGeneratedNever().HasComment("Identity employee id (iam.employee.id); no cross-module FK.");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(1).HasColumnType("character varying(20)").HasComment("Employee number.");
        builder.Property(x => x.DisplayName).HasColumnName("display_name").HasColumnOrder(2).HasColumnType("character varying(200)").HasComment("Display name; 'Anonymised Employee' after a GDPR erasure.");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnOrder(3).HasColumnType("boolean").HasComment("FALSE = left or anonymised.");
        builder.Property(x => x.AccountId).HasColumnName("account_id").HasColumnOrder(4).HasColumnType("uuid").HasComment("The employee's account (iam.app_user.id), if any: the actor id of the audit trail.");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the row; older events are ignored.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
        builder.HasIndex(x => x.AccountId).HasDatabaseName("ix_employee_snapshot_account").IsUnique().HasFilter("account_id IS NOT NULL");
    }
}
