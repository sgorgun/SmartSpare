using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>A role of <c>ref.assignment_role</c> (Platform reference data, ADR 0026), read-only.</summary>
internal sealed class RefAssignmentRole
{
    public string RecordKind { get; set; } = null!;

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public bool GrantsScope { get; set; }
}

/// <summary><c>ref.assignment_role</c>, read-only and outside Procurement's migrations.</summary>
internal sealed class RefAssignmentRoleConfiguration : IEntityTypeConfiguration<RefAssignmentRole>
{
    public void Configure(EntityTypeBuilder<RefAssignmentRole> builder)
    {
        builder.ToTable("assignment_role", "ref", t => t.ExcludeFromMigrations());
        builder.HasKey(x => new { x.RecordKind, x.Code });
        builder.Property(x => x.RecordKind).HasColumnName("record_kind").HasColumnType("character varying(20)");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnType("character varying(30)");
        builder.Property(x => x.Name).HasColumnName("name").HasColumnType("character varying(80)");
        builder.Property(x => x.GrantsScope).HasColumnName("grants_scope").HasColumnType("boolean");
    }
}

/// <summary>
/// <c>procurement.supplier_responsible</c> (PR 7k4a): the shared responsible-employee pattern of STAGE_7_PLAN 3.7 for
/// suppliers. Triggers and grants: <c>db/sql/procurement/0011_supplier_responsibles.sql</c>.
/// </summary>
internal sealed class SupplierResponsibleConfiguration : IEntityTypeConfiguration<SupplierResponsible>
{
    public void Configure(EntityTypeBuilder<SupplierResponsible> builder)
    {
        builder.ToTable("supplier_responsible", "procurement", t =>
        {
            t.HasComment("Responsible employees of a supplier with their assignment role (ADR 0026); the employee is an id of the Identity module. No role grants rights.");
            t.HasCheckConstraint("ck_supplier_responsible_kind", "record_kind = 'supplier'");
        });
        builder.HasKey(x => x.Id).HasName("pk_supplier_responsible");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnType("bigint").UseIdentityByDefaultColumn();
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").HasColumnType("integer");
        builder.Property(x => x.EmployeeId).HasColumnName("employee_id").HasColumnType("uuid").HasComment("Employee (iam.employee); no FK across modules.");
        builder.Property<string>("RecordKind").HasColumnName("record_kind").HasColumnType("character varying(20)").HasDefaultValue(SupplierResponsible.RecordKind)
            .HasComment("Always 'supplier'; part of the FK to ref.assignment_role.");
        builder.Property(x => x.Role).HasColumnName("assignment_role").HasColumnType("character varying(30)").HasComment("ref.assignment_role.code for suppliers.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property(x => x.CreatedBy).HasColumnName("created_by").HasColumnType("uuid").HasComment("User who assigned it.");
        builder.HasOne<RefAssignmentRole>().WithMany().HasForeignKey("RecordKind", nameof(SupplierResponsible.Role)).HasPrincipalKey(r => new { r.RecordKind, r.Code })
            .HasConstraintName("fk_supplier_responsible_role").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).HasPrincipalKey(s => s.Id)
            .HasConstraintName("fk_supplier_responsible_supplier").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.SupplierId, x.EmployeeId, x.Role }).IsUnique().HasDatabaseName("uq_supplier_responsible");
        builder.HasIndex(x => x.EmployeeId).HasDatabaseName("ix_supplier_responsible_employee");
    }
}
