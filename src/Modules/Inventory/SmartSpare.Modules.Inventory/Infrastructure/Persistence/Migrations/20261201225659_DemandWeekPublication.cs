using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Inventory's weekly demand for Forecasting (PR 8c1, ADR 0034 decision 1 and its amendment): the publication state of each
    /// hub x week and the planned-kit share of service order lines, then <c>inventory/0039</c> with the triggers, the claim and
    /// state functions and the initial marking of every week that already has demand.
    /// </summary>
    internal partial class DemandWeekPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demand_week_publication",
                schema: "inventory",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Hub of the week's demand."),
                    week_start = table.Column<DateOnly>(type: "date", nullable: false, comment: "Monday of the ISO week (Europe/Vilnius)."),
                    revision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L, comment: "Revision of the last published state; the copy applies only a newer one."),
                    dirty_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Since when the week has changes not yet published; NULL = published."),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Time of the last publication.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_week_publication", x => new { x.warehouse_id, x.week_start });
                    table.CheckConstraint("ck_demand_week_publication_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
                    table.CheckConstraint("ck_demand_week_publication_revision", "(revision >= 0)");
                },
                comment: "Publication state of each hub x ISO week of demand (ADR 0034): dirty since a demand movement, an exception flag or a planned-kit share changed it; published as DemandWeekChanged with the next revision by inventory.demand-publish.");

            migrationBuilder.CreateTable(
                name: "service_line_plan",
                schema: "inventory",
                columns: table => new
                {
                    service_order_line_id = table.Column<long>(type: "bigint", nullable: false, comment: "Fleet service order line; no cross-module FK."),
                    planned_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Quantity of the line the plan's kit prescribes; 0 for a repair or a part added beyond the kit."),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the share was recorded.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_service_line_plan", x => x.service_order_line_id);
                    table.CheckConstraint("ck_service_line_plan_qty", "(planned_qty >= (0)::numeric)");
                },
                comment: "Part of a service order line that the maintenance plan's kit prescribes (ADR 0034 amendment), from ServiceOrderCompleted; that part of the line's ISSUE_SERVICE is a planned kit, the rest repair demand.");

            migrationBuilder.CreateIndex(
                name: "ix_demand_week_publication_dirty",
                schema: "inventory",
                table: "demand_week_publication",
                column: "dirty_since",
                filter: "(dirty_since IS NOT NULL)");

            migrationBuilder.SqlResource(typeof(DemandWeekPublication).Assembly, "inventory/0039_demand_week_publication.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demand_week_publication",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "service_line_plan",
                schema: "inventory");
        }
    }
}
