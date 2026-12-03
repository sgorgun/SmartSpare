using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The maintenance backtest (PR 8g1b2, STAGE_8_PLAN 2.3, 14.3, #347): the projection made as of each rolling origin against the
    /// planned kits that followed, with and without the attach rate, and its grants (<c>forecasting/0017</c>).
    /// </summary>
    internal partial class MaintenanceBacktest : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "maintenance_backtest_run",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<int>(type: "integer", nullable: false, comment: "Run id.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    first_week = table.Column<DateOnly>(type: "date", nullable: false, comment: "First week of the 104-week window the origins index."),
                    started_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "When the run asked for its snapshots."),
                    finished_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "When its results were stored; NULL while running or after a failure.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_backtest_run", x => x.id);
                },
                comment: "A run of the maintenance projection's backtest at the base's rolling origins (STAGE_8_PLAN 2.3, 14.3).");

            migrationBuilder.CreateTable(
                name: "maintenance_backtest",
                schema: "forecast",
                columns: table => new
                {
                    run_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to forecast.maintenance_backtest_run."),
                    origin_number = table.Column<short>(type: "smallint", nullable: false, comment: "Origin 1-8 of the weekly design; 1-6 validation, 7-8 test."),
                    origin_week = table.Column<DateOnly>(type: "date", nullable: false, comment: "Monday of the origin week: the snapshot's as-of and the first forecast week."),
                    origin_set = table.Column<string>(type: "character varying(10)", nullable: false, comment: "validation or test."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Hub; no cross-module FK."),
                    variant = table.Column<string>(type: "character varying(12)", nullable: false, comment: "uncalibrated or attach_rate."),
                    rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean RMSSE over the scored series; NULL when none had a scale."),
                    mase = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean MASE over the scored series."),
                    bias = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean scaled bias (positive over-forecasts)."),
                    series_scored = table.Column<int>(type: "integer", nullable: false, comment: "Parts scored (a planned kit before the origin gives the scale)."),
                    weeks_scored = table.Column<int>(type: "integer", nullable: false, comment: "Planned-kit weeks scored: series x horizon."),
                    snapshot_id = table.Column<long>(type: "bigint", nullable: false, comment: "The backtest snapshot the projection came from.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_maintenance_backtest", x => new { x.run_id, x.origin_number, x.warehouse_id, x.variant });
                    table.CheckConstraint("ck_maintenance_backtest_origin_set", "origin_set IN ('validation', 'test')");
                    table.CheckConstraint("ck_maintenance_backtest_scored", "series_scored >= 0 AND weeks_scored >= 0 AND (series_scored = 0) = (rmsse IS NULL)");
                    table.CheckConstraint("ck_maintenance_backtest_variant", "variant IN ('uncalibrated', 'attach_rate')");
                    table.ForeignKey(
                        name: "fk_maintenance_backtest_run",
                        column: x => x.run_id,
                        principalSchema: "forecast",
                        principalTable: "maintenance_backtest_run",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_maintenance_backtest_snapshot",
                        column: x => x.snapshot_id,
                        principalSchema: "forecast",
                        principalTable: "planning_snapshot",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "The maintenance projection made as of each rolling origin against the planned kits that followed, with and without the attach rate (STAGE_8_PLAN 2.3, 14.3): RMSSE, MASE and scaled bias per origin, hub and variant, for the thesis (8l).");

            migrationBuilder.SqlResource(typeof(MaintenanceBacktest).Assembly, "forecasting/0017_maintenance_backtest.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "maintenance_backtest",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "maintenance_backtest_run",
                schema: "forecast");
        }
    }
}
