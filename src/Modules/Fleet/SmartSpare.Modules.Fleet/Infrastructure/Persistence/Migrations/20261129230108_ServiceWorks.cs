using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Service works with their standard kits (PR 7m1, STAGE_7_PLAN 3.5): the two tables and their indexes; then
    /// <c>fleet/0020</c> adds the audit, permission, archived-reference, active-part and archive triggers and makes service
    /// works a reason not to archive a machine model.
    /// </summary>
    internal partial class ServiceWorks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "service_work",
                schema: "fleet",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false, comment: "Surrogate primary key.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    code = table.Column<string>(type: "character varying(20)", nullable: false, comment: "Operation code, e.g. ENG-OIL; fixed after creation except for an administrator."),
                    name = table.Column<string>(type: "character varying(120)", nullable: false, comment: "Name, e.g. Engine oil and filter change."),
                    norm_hours = table.Column<decimal>(type: "numeric(5,2)", nullable: false, comment: "Norm hours of a mechanic."),
                    model_id = table.Column<int>(type: "integer", nullable: true, comment: "Machine model it applies to (fleet.machine_model), or NULL."),
                    brand_id = table.Column<short>(type: "smallint", nullable: true, comment: "Brand it applies to (Inventory brand id, named by fleet.brand_snapshot), or NULL; both NULL = any machine."),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false, defaultValueSql: "false", comment: "Archived instead of deleted: kept on plans and orders, cannot be chosen (SS500)."),
                    archived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    archived_by = table.Column<Guid>(type: "uuid", nullable: true, comment: "User who archived the record (iam.app_user)."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change (maintained by trigger)."),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_work", x => x.id);
                    table.CheckConstraint("ck_service_work_archived", "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");
                    table.CheckConstraint("ck_service_work_code", "((code)::text ~ '^[A-Z0-9-]{2,20}$'::text)");
                    table.CheckConstraint("ck_service_work_model_or_brand", "((model_id IS NULL) OR (brand_id IS NULL))");
                    table.CheckConstraint("ck_service_work_norm_hours", "((norm_hours > (0)::numeric) AND (norm_hours <= 999.99))");
                    table.ForeignKey(
                        name: "fk_service_work_model",
                        column: x => x.model_id,
                        principalSchema: "fleet",
                        principalTable: "machine_model",
                        principalColumn: "id");
                },
                comment: "Service work: an operation of a maintenance plan or a repair with norm hours and a standard kit; a catalogue of the shared master-data mechanism.");

            migrationBuilder.CreateTable(
                name: "service_work_part",
                schema: "fleet",
                columns: table => new
                {
                    service_work_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to fleet.service_work."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id, from fleet.part_snapshot."),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Quantity of the part in the standard kit.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_work_part", x => new { x.service_work_id, x.part_id });
                    table.CheckConstraint("ck_service_work_part_qty", "(quantity > (0)::numeric)");
                    table.ForeignKey(
                        name: "fk_service_work_part_part",
                        column: x => x.part_id,
                        principalSchema: "fleet",
                        principalTable: "part_snapshot",
                        principalColumn: "part_id");
                    table.ForeignKey(
                        name: "fk_service_work_part_work",
                        column: x => x.service_work_id,
                        principalSchema: "fleet",
                        principalTable: "service_work",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Standard kit of a service work: one row per part with its quantity.");

            migrationBuilder.CreateIndex(
                name: "ix_service_work_code_trgm",
                schema: "fleet",
                table: "service_work",
                column: "code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_service_work_model",
                schema: "fleet",
                table: "service_work",
                column: "model_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_work_name_trgm",
                schema: "fleet",
                table: "service_work",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "uq_service_work_code",
                schema: "fleet",
                table: "service_work",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_service_work_part_part",
                schema: "fleet",
                table: "service_work_part",
                column: "part_id");

            migrationBuilder.SqlResource(typeof(ServiceWorks).Assembly, "fleet/0020_service_works.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "service_work_part",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "service_work",
                schema: "fleet");
        }
    }
}
