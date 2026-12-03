using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The planning snapshot, maintenance side (PR 8g1b1, STAGE_8_PLAN 2.3, #347): Fleet's projected maintenance demand per snapshot,
    /// hub, part and week, with its grants and the apply function (<c>forecasting/0016</c>).
    /// </summary>
    internal partial class SnapshotMaintenance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "snapshot_maintenance_input",
                schema: "forecast",
                columns: table => new
                {
                    snapshot_id = table.Column<long>(type: "bigint", nullable: false, comment: "Reference to forecast.planning_snapshot."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Home hub of the machines; no cross-module FK."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Kit part; no cross-module FK."),
                    week_start = table.Column<DateOnly>(type: "date", nullable: false, comment: "Monday of the ISO week the services fall due in."),
                    source = table.Column<string>(type: "character varying(12)", nullable: false, comment: "projected (plans, calibrated) or open_order (unheld kit of an open order, rate 1)."),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Calibrated quantity: kit x due services x attach rate."),
                    uncalibrated_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Kit x due services, before the attach rate."),
                    attach_rate = table.Column<decimal>(type: "numeric(5,4)", nullable: false, comment: "Quantity / uncalibrated quantity (14.3)."),
                    machine_count = table.Column<int>(type: "integer", nullable: false, comment: "Machines behind the line (the installed base)."),
                    machine_model_ids = table.Column<int[]>(type: "integer[]", nullable: false, comment: "Fleet machine model ids behind the line; never customers.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_snapshot_maintenance_input", x => new { x.snapshot_id, x.warehouse_id, x.part_id, x.week_start, x.source });
                    table.CheckConstraint("ck_snapshot_maintenance_input_rate", "attach_rate >= 0 AND attach_rate <= 1");
                    table.CheckConstraint("ck_snapshot_maintenance_input_source", "source IN ('projected', 'open_order')");
                    table.CheckConstraint("ck_snapshot_maintenance_input_week_monday", "EXTRACT(isodow FROM week_start) = 1");
                    table.ForeignKey(
                        name: "fk_snapshot_maintenance_input_snapshot",
                        column: x => x.snapshot_id,
                        principalSchema: "forecast",
                        principalTable: "planning_snapshot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Maintenance demand per hub, part and ISO week as Fleet projected it for a planning snapshot (MaintenanceDemandCaptured, STAGE_8_PLAN 2.3): the additive maintenance part of the forecast. Written only by forecast.apply_maintenance_demand.");

            migrationBuilder.SqlResource(typeof(SnapshotMaintenance).Assembly, "forecasting/0016_snapshot_maintenance.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "snapshot_maintenance_input",
                schema: "forecast");
        }
    }
}
