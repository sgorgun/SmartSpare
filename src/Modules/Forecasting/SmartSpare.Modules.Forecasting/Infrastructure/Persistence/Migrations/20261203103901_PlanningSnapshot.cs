using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The planning snapshot, stock side (PR 8g1a2, STAGE_8_PLAN 2.2, #335): the snapshot with its expected hubs, the answers per
    /// hub and source, and Inventory's stock positions per snapshot, with their grants and the apply function
    /// (<c>forecasting/0015</c>).
    /// </summary>
    internal partial class PlanningSnapshot : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planning_snapshot",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false, comment: "Snapshot id, carried by the request and every answer.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    as_of = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "The moment the inputs describe (a past rolling origin for a backtest snapshot)."),
                    horizon_weeks = table.Column<short>(type: "smallint", nullable: false, comment: "Weeks the maintenance projection covers."),
                    is_backtest = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE for a backtest snapshot: maintenance only, no stock answer."),
                    expected_hubs = table.Column<short[]>(type: "smallint[]", nullable: false, comment: "Hubs active in the warehouse copy at the request; each must answer."),
                    status = table.Column<string>(type: "character varying(10)", nullable: false, comment: "awaiting, complete or timed_out."),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "When the snapshot was asked for; the timeout counts from here."),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "When it was found complete or timed out."),
                    missing = table.Column<string>(type: "text", nullable: true, comment: "The answers still missing at the timeout, e.g. 'KLP (stock)'.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planning_snapshot", x => x.id);
                    table.CheckConstraint("ck_planning_snapshot_finished", "(status = 'awaiting') = (finished_at IS NULL)");
                    table.CheckConstraint("ck_planning_snapshot_horizon", "horizon_weeks BETWEEN 1 AND 52");
                    table.CheckConstraint("ck_planning_snapshot_missing", "(status = 'timed_out') = (missing IS NOT NULL)");
                    table.CheckConstraint("ck_planning_snapshot_status", "status IN ('awaiting', 'complete', 'timed_out')");
                },
                comment: "A planning snapshot asked of Inventory (stock) and Fleet (maintenance) by PlanningSnapshotRequested (STAGE_8_PLAN 2.2); complete when every hub active at the request has answered, timed out after 10 minutes with the missing answers named.");

            migrationBuilder.CreateTable(
                name: "snapshot_answer",
                schema: "forecast",
                columns: table => new
                {
                    snapshot_id = table.Column<long>(type: "bigint", nullable: false, comment: "Reference to forecast.planning_snapshot."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory warehouse id; no cross-module FK."),
                    source = table.Column<string>(type: "character varying(12)", nullable: false, comment: "stock or maintenance."),
                    captured_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "When the answering module read its data."),
                    line_count = table.Column<int>(type: "integer", nullable: false, comment: "Lines in the answer."),
                    answered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "When the answer was applied.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_snapshot_answer", x => new { x.snapshot_id, x.warehouse_id, x.source });
                    table.CheckConstraint("ck_snapshot_answer_lines", "line_count >= 0");
                    table.CheckConstraint("ck_snapshot_answer_source", "source IN ('stock', 'maintenance')");
                    table.ForeignKey(
                        name: "fk_snapshot_answer_snapshot",
                        column: x => x.snapshot_id,
                        principalSchema: "forecast",
                        principalTable: "planning_snapshot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Each hub's answer to a planning snapshot per source (stock, maintenance). Written only by forecast.apply_stock_positions (and the maintenance twin of 8g1b).");

            migrationBuilder.CreateTable(
                name: "snapshot_stock_input",
                schema: "forecast",
                columns: table => new
                {
                    snapshot_id = table.Column<long>(type: "bigint", nullable: false, comment: "Reference to forecast.planning_snapshot."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory warehouse id; no cross-module FK."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id; no cross-module FK."),
                    available_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "On hand minus reserved."),
                    in_transit_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Transfers dispatched to the hub plus open purchase receipts expected there."),
                    safety_stock_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Inventory's safety stock; used only when levels_set_by_planner (14.2)."),
                    max_stock_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: true, comment: "Maximum stock; caps the order-up-to level whenever set."),
                    levels_set_by_planner = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE = a planner set the levels: the manual safety stock wins over the computed one."),
                    levels_set_by = table.Column<string>(type: "character varying(200)", nullable: true, comment: "The planner as named in record history (e.g. Rasa K.)."),
                    levels_set_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "When the planner set the levels.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_snapshot_stock_input", x => new { x.snapshot_id, x.warehouse_id, x.part_id });
                    table.ForeignKey(
                        name: "fk_snapshot_stock_input_snapshot",
                        column: x => x.snapshot_id,
                        principalSchema: "forecast",
                        principalTable: "planning_snapshot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Stock positions and levels per hub and part as Inventory reported them for a planning snapshot (StockPositionsCaptured, STAGE_8_PLAN 2.2); a run and its explanation use them as of the snapshot (NFR08). Written only by forecast.apply_stock_positions.");

            migrationBuilder.CreateIndex(
                name: "ix_planning_snapshot_awaiting",
                schema: "forecast",
                table: "planning_snapshot",
                column: "requested_at",
                filter: "(status = 'awaiting')");

            migrationBuilder.SqlResource(typeof(PlanningSnapshot).Assembly, "forecasting/0015_planning_snapshot.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "snapshot_answer",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "snapshot_stock_input",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "planning_snapshot",
                schema: "forecast");
        }
    }
}
