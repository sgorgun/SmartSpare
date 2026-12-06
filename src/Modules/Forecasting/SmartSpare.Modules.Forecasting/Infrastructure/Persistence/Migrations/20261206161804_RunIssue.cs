using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The forecast run's issues (PR 8g2c, STAGE_8_PLAN 15.8): <c>run_issue</c> lists the series a run skipped for invalid or
    /// unknown input and its fallback from a missing or corrupt model file; grants in <c>forecasting/0022</c>.
    /// </summary>
    internal partial class RunIssue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "run_issue",
                schema: "forecast",
                columns: table => new
                {
                    forecast_run_id = table.Column<long>(type: "bigint", nullable: false, comment: "The forecast run."),
                    issue_no = table.Column<int>(type: "integer", nullable: false, comment: "Number of the issue within its run, from 1."),
                    code = table.Column<string>(type: "character varying(20)", nullable: false, comment: "NEGATIVE_QUANTITY, MISSING_QUANTITY, EMPTY_SERIES, UNKNOWN_HUB, UNKNOWN_PART and UNKNOWN_KEY_PART skip a series; MODEL_UNAVAILABLE: the series the model would serve took their best baseline."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: true, comment: "Inventory hub id of the series; no cross-module FK; NULL for MODEL_UNAVAILABLE."),
                    part_id = table.Column<long>(type: "bigint", nullable: true, comment: "The unknown part (UNKNOWN_PART, UNKNOWN_KEY_PART); no cross-module FK."),
                    group_id = table.Column<long>(type: "bigint", nullable: true, comment: "Demand key of the series; no cross-module FK."),
                    detail = table.Column<string>(type: "character varying(500)", nullable: false, comment: "What was found and what the run did, in plain language."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the issue was recorded.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_run_issue", x => new { x.forecast_run_id, x.issue_no });
                    table.CheckConstraint("ck_run_issue_code", "((code)::text = ANY (ARRAY['NEGATIVE_QUANTITY'::text, 'MISSING_QUANTITY'::text, 'EMPTY_SERIES'::text, 'UNKNOWN_HUB'::text, 'UNKNOWN_PART'::text, 'UNKNOWN_KEY_PART'::text, 'MODEL_UNAVAILABLE'::text]))");
                    table.CheckConstraint("ck_run_issue_no", "(issue_no >= 1)");
                    table.ForeignKey(
                        name: "fk_run_issue_run",
                        column: x => x.forecast_run_id,
                        principalSchema: "forecast",
                        principalTable: "forecast_run",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Per forecast run: the series it skipped because of invalid or unknown input, and a fallback from a missing or corrupt model file, each with a code (STAGE_8_PLAN 15.8). Written only by the run (app_ml).");

            migrationBuilder.SqlResource(typeof(RunIssue).Assembly, "forecasting/0022_run_issue.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "run_issue",
                schema: "forecast");
        }
    }
}
