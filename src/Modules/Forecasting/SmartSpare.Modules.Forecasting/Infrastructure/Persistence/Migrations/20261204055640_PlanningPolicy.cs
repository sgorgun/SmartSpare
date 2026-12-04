using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The planning policy (PR 8g2a, STAGE_8_PLAN 5.1): <c>forecast.planning_policy</c>, one row with the service level, the
    /// review period and the horizon; its seed row, grants and audit and permission triggers in <c>forecasting/0018</c>.
    /// </summary>
    internal partial class PlanningPolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "planning_policy",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Always 1: the table holds the one policy (the audit trail names the record by it)."),
                    service_level = table.Column<decimal>(type: "numeric(4,3)", nullable: false, comment: "Target cycle service level (0.800-0.999): the probability of no stock-out within a cover period; z follows from it."),
                    review_weeks = table.Column<short>(type: "smallint", nullable: false, comment: "Review period R in weeks: the time until the next forecast run, covered by the order-up-to level."),
                    horizon_weeks = table.Column<short>(type: "smallint", nullable: false, comment: "Forecast horizon of a run in weeks (4-12)."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change (maintained by trigger)."),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_planning_policy", x => x.id);
                    table.CheckConstraint("ck_planning_policy_horizon_weeks", "((horizon_weeks >= 4) AND (horizon_weeks <= 12))");
                    table.CheckConstraint("ck_planning_policy_review_weeks", "((review_weeks >= 1) AND (review_weeks <= 4))");
                    table.CheckConstraint("ck_planning_policy_service_level", "((service_level >= 0.800) AND (service_level <= 0.999))");
                    table.CheckConstraint("ck_planning_policy_single_row", "(id = 1)");
                },
                comment: "The planning policy of the forecast runs (one row): the service level, the review period and the horizon.");

            migrationBuilder.SqlResource(typeof(PlanningPolicy).Assembly, "forecasting/0018_planning_policy.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "planning_policy",
                schema: "forecast");
        }
    }
}
