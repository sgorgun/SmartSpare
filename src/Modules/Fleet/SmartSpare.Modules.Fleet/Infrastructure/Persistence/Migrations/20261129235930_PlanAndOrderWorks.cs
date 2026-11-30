using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Plans and orders carry service works (PR 7m2, STAGE_7_PLAN 4.3): the review mark on works, the plan and order work
    /// links, no FK from kits to the part copy; then <c>fleet/0021</c> turns every plan kit into a service work, replaces
    /// the table <c>fleet.maintenance_plan_part</c> by a view with the same name and columns, and makes the draft write the
    /// order's works. The generated DropTable of the kit table is left to the script, which first copies its rows.
    /// </summary>
    internal partial class PlanAndOrderWorks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_service_work_part_part",
                schema: "fleet",
                table: "service_work_part");

            migrationBuilder.AddColumn<bool>(
                name: "norm_hours_review",
                schema: "fleet",
                table: "service_work",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "TRUE: the norm hours are a placeholder from the 7m2 data migration and need review; any save clears it.")
                .Annotation("Relational:ColumnOrder", 11);

            migrationBuilder.CreateTable(
                name: "maintenance_plan_work",
                schema: "fleet",
                columns: table => new
                {
                    maintenance_plan_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to fleet.maintenance_plan."),
                    service_work_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to fleet.service_work.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_plan_work", x => new { x.maintenance_plan_id, x.service_work_id });
                    table.ForeignKey(
                        name: "fk_maintenance_plan_work_plan",
                        column: x => x.maintenance_plan_id,
                        principalSchema: "fleet",
                        principalTable: "maintenance_plan",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_maintenance_plan_work_work",
                        column: x => x.service_work_id,
                        principalSchema: "fleet",
                        principalTable: "service_work",
                        principalColumn: "id");
                },
                comment: "The service works of a maintenance plan; the plan's kit is the sum of their kits (fleet.maintenance_plan_part).");

            migrationBuilder.CreateTable(
                name: "service_order_work",
                schema: "fleet",
                columns: table => new
                {
                    service_order_id = table.Column<long>(type: "bigint", nullable: false, comment: "Reference to fleet.service_order."),
                    service_work_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to fleet.service_work."),
                    norm_hours = table.Column<decimal>(type: "numeric(5,2)", nullable: false, comment: "Norm hours of the work when the order was drafted.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_order_work", x => new { x.service_order_id, x.service_work_id });
                    table.CheckConstraint("ck_service_order_work_norm_hours", "((norm_hours > (0)::numeric) AND (norm_hours <= 999.99))");
                    table.ForeignKey(
                        name: "fk_service_order_work_order",
                        column: x => x.service_order_id,
                        principalSchema: "fleet",
                        principalTable: "service_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_service_order_work_work",
                        column: x => x.service_work_id,
                        principalSchema: "fleet",
                        principalTable: "service_work",
                        principalColumn: "id");
                },
                comment: "The service works of a service order with their norm hours when it was drafted; a later change of the work never changes the order.");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plan_work_work",
                schema: "fleet",
                table: "maintenance_plan_work",
                column: "service_work_id");

            migrationBuilder.CreateIndex(
                name: "ix_service_order_work_work",
                schema: "fleet",
                table: "service_order_work",
                column: "service_work_id");

            migrationBuilder.SqlResource(typeof(PlanAndOrderWorks).Assembly, "fleet/0021_plan_and_order_works.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "maintenance_plan_work",
                schema: "fleet");

            migrationBuilder.DropTable(
                name: "service_order_work",
                schema: "fleet");

            migrationBuilder.DropColumn(
                name: "norm_hours_review",
                schema: "fleet",
                table: "service_work");

            migrationBuilder.CreateTable(
                name: "maintenance_plan_part",
                schema: "fleet",
                columns: table => new
                {
                    maintenance_plan_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to fleet.maintenance_plan."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Reference to catalog.part."),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Quantity of the part in the service kit.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_plan_part", x => new { x.maintenance_plan_id, x.part_id });
                    table.CheckConstraint("ck_maintenance_plan_part_qty", "(quantity > (0)::numeric)");
                    table.ForeignKey(
                        name: "fk_maintenance_plan_part_plan",
                        column: x => x.maintenance_plan_id,
                        principalSchema: "fleet",
                        principalTable: "maintenance_plan",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Service kit / bill of materials of a maintenance plan (M:N plan <-> part with quantity).");

            migrationBuilder.CreateIndex(
                name: "ix_maintenance_plan_part_part",
                schema: "fleet",
                table: "maintenance_plan_part",
                column: "part_id");

            migrationBuilder.AddForeignKey(
                name: "fk_service_work_part_part",
                schema: "fleet",
                table: "service_work_part",
                column: "part_id",
                principalSchema: "fleet",
                principalTable: "part_snapshot",
                principalColumn: "part_id");
        }
    }
}
