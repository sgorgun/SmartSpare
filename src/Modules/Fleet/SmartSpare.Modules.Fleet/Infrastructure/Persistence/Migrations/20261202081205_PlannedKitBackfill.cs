using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The planned-kit share on every service order line (ADR 0034 amendment, STAGE_8_PLAN 12.1 and 14.3): the column
    /// <c>qty_planned</c>, set at completion by a trigger and backfilled for orders completed before PR 8c1
    /// (<c>fleet/0025</c>); <c>fleet.planned-kit-publish</c> sends the shares to Inventory.
    /// </summary>
    internal partial class PlannedKitBackfill : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "qty_planned",
                schema: "fleet",
                table: "service_order_line",
                type: "numeric(12,3)",
                nullable: false,
                defaultValueSql: "0",
                comment: "Part of the line the maintenance plan's kit prescribes, set at completion (ADR 0034 amendment); 0 for a repair or an added part.")
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddCheckConstraint(
                name: "ck_service_order_line_planned",
                schema: "fleet",
                table: "service_order_line",
                sql: "(qty_planned >= (0)::numeric)");

            migrationBuilder.SqlResource(typeof(PlannedKitBackfill).Assembly, "fleet/0025_planned_kit_backfill.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_service_order_line_planned",
                schema: "fleet",
                table: "service_order_line");

            migrationBuilder.DropColumn(
                name: "qty_planned",
                schema: "fleet",
                table: "service_order_line");
        }
    }
}
