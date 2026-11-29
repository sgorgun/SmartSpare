using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Fleet's read-only copy of Identity's employees (ADR 0029 amendment 2, PR 7l1a), for the names in the history of Fleet's
    /// catalogues; then <c>fleet/0014</c> adds its grants and its only write path, <c>fleet.apply_employees</c>.
    /// </summary>
    internal partial class EmployeeSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "employee_snapshot",
                schema: "fleet",
                columns: table => new
                {
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Identity employee id (iam.employee.id); no cross-module FK."),
                    code = table.Column<string>(type: "character varying(20)", nullable: false, comment: "Employee number."),
                    display_name = table.Column<string>(type: "character varying(200)", nullable: false, comment: "Display name; 'Anonymised Employee' after a GDPR erasure."),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "FALSE = left or anonymised."),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The employee's account (iam.app_user.id), if any: the actor id of the audit trail."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_snapshot", x => x.employee_id);
                },
                comment: "Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by fleet.apply_employees. Holds a display name (personal data, anonymised with the employee).");

            migrationBuilder.CreateIndex(
                name: "ix_employee_snapshot_account",
                schema: "fleet",
                table: "employee_snapshot",
                column: "account_id",
                unique: true,
                filter: "account_id IS NOT NULL");

            migrationBuilder.SqlResource(typeof(EmployeeSnapshot).Assembly, "fleet/0014_employee_snapshot.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_snapshot",
                schema: "fleet");
        }
    }
}
