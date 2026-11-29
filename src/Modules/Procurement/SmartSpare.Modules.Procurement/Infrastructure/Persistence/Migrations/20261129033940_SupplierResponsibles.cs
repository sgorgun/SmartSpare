using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Responsible employees of suppliers (PR 7k4a): <c>procurement.supplier_responsible</c>, then <c>procurement/0011</c> with the audit and
    /// permission triggers and the grants.
    /// </summary>
    internal partial class SupplierResponsibles : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "supplier_responsible",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    supplier_id = table.Column<int>(type: "integer", nullable: false),
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Employee (iam.employee); no FK across modules."),
                    assignment_role = table.Column<string>(type: "character varying(30)", nullable: false, comment: "ref.assignment_role.code for suppliers."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "User who assigned it."),
                    record_kind = table.Column<string>(type: "character varying(20)", nullable: true, defaultValue: "supplier", comment: "Always 'supplier'; part of the FK to ref.assignment_role.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_responsible", x => x.id);
                    table.CheckConstraint("ck_supplier_responsible_kind", "record_kind = 'supplier'");
                    table.ForeignKey(
                        name: "fk_supplier_responsible_role",
                        columns: x => new { x.record_kind, x.assignment_role },
                        principalSchema: "ref",
                        principalTable: "assignment_role",
                        principalColumns: new[] { "record_kind", "code" },
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_supplier_responsible_supplier",
                        column: x => x.supplier_id,
                        principalSchema: "procurement",
                        principalTable: "supplier",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "Responsible employees of a supplier with their assignment role (ADR 0026); the employee is an id of the Identity module. No role grants rights.");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_responsible_employee",
                schema: "procurement",
                table: "supplier_responsible",
                column: "employee_id");

            migrationBuilder.CreateIndex(
                name: "uq_supplier_responsible",
                schema: "procurement",
                table: "supplier_responsible",
                columns: new[] { "supplier_id", "employee_id", "assignment_role" },
                unique: true);

            migrationBuilder.SqlResource(typeof(SupplierResponsibles).Assembly, "procurement/0011_supplier_responsibles.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "supplier_responsible",
                schema: "procurement");
        }
    }
}
