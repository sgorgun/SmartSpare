using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forecasting's weekly demand copy (PR 8c1, ADR 0034 decision 1), then <c>forecasting/0006</c> with the grants and the
    /// apply function.
    /// </summary>
    internal partial class DemandWeekCopy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demand_week_copy",
                schema: "forecast",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory hub id; no cross-module FK."),
                    week_start = table.Column<DateOnly>(type: "date", nullable: false, comment: "Monday of the ISO week (Europe/Vilnius)."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id; no cross-module FK."),
                    sale_qty = table.Column<decimal>(type: "numeric(14,3)", nullable: false, comment: "Demand other than service issues: counter sales and imported ERP history."),
                    repair_qty = table.Column<decimal>(type: "numeric(14,3)", nullable: false, comment: "Service issues of repair orders and of parts added beyond a plan's kit."),
                    planned_kit_qty = table.Column<decimal>(type: "numeric(14,3)", nullable: false, comment: "Service issues a maintenance plan's kit prescribes; never part of the statistical series.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_week_copy", x => new { x.warehouse_id, x.week_start, x.part_id });
                    table.CheckConstraint("ck_demand_week_copy_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
                    table.CheckConstraint("ck_demand_week_copy_qty", "((sale_qty >= (0)::numeric) AND (repair_qty >= (0)::numeric) AND (planned_kit_qty >= (0)::numeric))");
                },
                comment: "Read-only copy of Inventory's weekly demand per hub and part (ADR 0034), fed by DemandWeekChanged; the statistical series is sale + repair, planned kits come from the maintenance projection. Written only by forecast.apply_demand_week.");

            migrationBuilder.CreateTable(
                name: "demand_week_revision",
                schema: "forecast",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory hub id; no cross-module FK."),
                    week_start = table.Column<DateOnly>(type: "date", nullable: false, comment: "Monday of the ISO week (Europe/Vilnius)."),
                    revision = table.Column<long>(type: "bigint", nullable: false, comment: "Revision of the applied state."),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the revision was applied.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_week_revision", x => new { x.warehouse_id, x.week_start });
                    table.CheckConstraint("ck_demand_week_revision_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
                },
                comment: "Newest DemandWeekChanged revision applied per hub x week; an older or repeated event is ignored. Written only by forecast.apply_demand_week.");

            migrationBuilder.CreateIndex(
                name: "ix_demand_week_copy_part",
                schema: "forecast",
                table: "demand_week_copy",
                columns: new[] { "part_id", "warehouse_id", "week_start" });

            migrationBuilder.SqlResource(typeof(DemandWeekCopy).Assembly, "forecasting/0006_demand_week_copy.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demand_week_copy",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "demand_week_revision",
                schema: "forecast");
        }
    }
}
