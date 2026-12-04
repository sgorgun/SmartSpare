using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The forecast run's outputs (PR 8g2b1, STAGE_8_PLAN 5.1-5.2): the parts and interval of <c>demand_forecast</c>,
    /// <c>series_plan</c>, the run's timings, series count and snapshot, and what the training stores for a run (sigma per series,
    /// <c>interval_calibration</c>); grants in <c>forecasting/0020</c>.
    /// </summary>
    internal partial class ForecastRun : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<int>(
                name: "model_version_id",
                schema: "forecast",
                table: "forecast_run",
                type: "integer",
                nullable: true,
                comment: "A class version of the training the run served (every class version of a training shares its model file); NULL until the run has computed.",
                oldClrType: typeof(int),
                oldType: "integer",
                oldComment: "Reference to forecast.ml_model_version.");

            migrationBuilder.AddColumn<long>(
                name: "planning_snapshot_id",
                schema: "forecast",
                table: "forecast_run",
                type: "bigint",
                nullable: true,
                comment: "The planning snapshot whose stock and maintenance inputs the run used (ADR 0034 decision 1).")
                .Annotation("Relational:ColumnOrder", 12);

            migrationBuilder.AddColumn<int>(
                name: "series_count",
                schema: "forecast",
                table: "forecast_run",
                type: "integer",
                nullable: true,
                comment: "Series (hub x demand key) the run forecast.")
                .Annotation("Relational:ColumnOrder", 11);

            migrationBuilder.AddColumn<string>(
                name: "timings",
                schema: "forecast",
                table: "forecast_run",
                type: "jsonb",
                nullable: true,
                comment: "Phase timings in milliseconds (read, features, inference, plan, write; NFR02, STAGE_8_PLAN 7).")
                .Annotation("Relational:ColumnOrder", 10);

            migrationBuilder.AddColumn<decimal>(
                name: "base_qty",
                schema: "forecast",
                table: "demand_forecast",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Stochastic base: the served method's forecast, split to the part by its 52-week share (STAGE_8_PLAN 5.1); NULL for the demo's synthetic rows.")
                .Annotation("Relational:ColumnOrder", 5);

            migrationBuilder.AddColumn<decimal>(
                name: "lower_qty",
                schema: "forecast",
                table: "demand_forecast",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Lower bound of the 80 % interval of forecast_qty (the 90 % error quantile of the served methods, floored at zero).")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddColumn<decimal>(
                name: "maintenance_qty",
                schema: "forecast",
                table: "demand_forecast",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Deterministic maintenance demand from the run's planning snapshot; forecast_qty = base_qty + maintenance_qty.")
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<decimal>(
                name: "upper_qty",
                schema: "forecast",
                table: "demand_forecast",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Upper bound of the 80 % interval of forecast_qty (the 10 % error quantile); maintenance adds no width.")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddColumn<decimal>(
                name: "sigma_choice",
                schema: "forecast",
                table: "backtest_series",
                type: "numeric(12,4)",
                nullable: true,
                comment: "σ of the selected method: one-step-ahead RMSE on the validation origins, floored at the class median (STAGE_8_PLAN 5.1).")
                .Annotation("Relational:ColumnOrder", 11);

            migrationBuilder.AddColumn<decimal>(
                name: "sigma_fallback",
                schema: "forecast",
                table: "backtest_series",
                type: "numeric(12,4)",
                nullable: true,
                comment: "σ of the fallback baseline, likewise: used when the class fails the gate on the served policy.")
                .Annotation("Relational:ColumnOrder", 12);

            migrationBuilder.CreateTable(
                name: "interval_calibration",
                schema: "forecast",
                columns: table => new
                {
                    model_version_id = table.Column<int>(type: "integer", nullable: false, comment: "The class version."),
                    policy = table.Column<string>(type: "character varying(8)", nullable: false, comment: "choice = each series' selected method (a class that passed the gate); fallback = each series' best baseline."),
                    band = table.Column<short>(type: "smallint", nullable: false, comment: "Horizon band: 1 = weeks 1-4, 2 = 5-8, 3 = 9-12."),
                    lower_error = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "10 % quantile of forecast - actual."),
                    upper_error = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "90 % quantile of forecast - actual.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_interval_calibration", x => new { x.model_version_id, x.policy, x.band });
                    table.CheckConstraint("ck_interval_calibration_band", "((band >= 1) AND (band <= 3))");
                    table.CheckConstraint("ck_interval_calibration_order", "(lower_error <= upper_error)");
                    table.CheckConstraint("ck_interval_calibration_policy", "((policy)::text = ANY (ARRAY['choice'::text, 'fallback'::text]))");
                    table.ForeignKey(
                        name: "fk_interval_calibration_model",
                        column: x => x.model_version_id,
                        principalSchema: "forecast",
                        principalTable: "ml_model_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Error quantiles of the served methods per class version, serving policy and horizon band: the 80 % interval of a forecast run (STAGE_8_PLAN 5.1).");

            migrationBuilder.CreateTable(
                name: "series_plan",
                schema: "forecast",
                columns: table => new
                {
                    forecast_run_id = table.Column<long>(type: "bigint", nullable: false, comment: "The forecast run."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory hub id; no cross-module FK."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Part id; no cross-module FK."),
                    group_id = table.Column<long>(type: "bigint", nullable: true, comment: "Demand key of the series that served the part; NULL for a part with maintenance demand only."),
                    pooled = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE when the series pools several parts (ADR 0027)."),
                    method = table.Column<string>(type: "character varying(15)", nullable: true, comment: "The served method (forecast_method's names); NULL for maintenance only."),
                    demand_class_code = table.Column<string>(type: "character varying(15)", nullable: true, comment: "Demand class of the series."),
                    mean_weekly_demand = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Mean weekly total forecast (base + maintenance) over the lead time."),
                    sigma = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "σ: the series' one-step RMSE floored at its class median, scaled by the part's share."),
                    lead_time_weeks = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Lead time L in weeks."),
                    lead_time_source = table.Column<string>(type: "character varying(8)", nullable: false, comment: "supplier = the primary supplier's lead time; default = the dealer's default; none = no lead time known yet."),
                    z = table.Column<decimal>(type: "numeric(5,3)", nullable: false, comment: "Safety factor of the policy's service level."),
                    review_weeks = table.Column<short>(type: "smallint", nullable: false, comment: "Review period R of the policy."),
                    safety_stock_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "SS = z · σ · √(L + R), or the planner's level (safety_stock_source = planner)."),
                    safety_stock_source = table.Column<string>(type: "character varying(8)", nullable: false, comment: "computed, or planner when a planner set the level (STAGE_8_PLAN 14.2)."),
                    reorder_point_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "ROP = mean weekly demand · L + SS."),
                    base_over_review = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "(a) base demand over R."),
                    maintenance_over_cover = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "(b) maintenance demand over R + L."),
                    lead_time_buffer = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "(c) base demand over L.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_series_plan", x => new { x.forecast_run_id, x.warehouse_id, x.part_id });
                    table.CheckConstraint("ck_series_plan_lead_time_source", "((lead_time_source)::text = ANY (ARRAY['supplier'::text, 'default'::text, 'none'::text]))");
                    table.CheckConstraint("ck_series_plan_quantities", "((mean_weekly_demand >= (0)::numeric) AND (sigma >= (0)::numeric) AND (lead_time_weeks >= (0)::numeric) AND (safety_stock_qty >= (0)::numeric) AND (reorder_point_qty >= (0)::numeric) AND (base_over_review >= (0)::numeric) AND (maintenance_over_cover >= (0)::numeric) AND (lead_time_buffer >= (0)::numeric))");
                    table.CheckConstraint("ck_series_plan_review", "((review_weeks >= 1) AND (review_weeks <= 4))");
                    table.CheckConstraint("ck_series_plan_safety_stock_source", "((safety_stock_source)::text = ANY (ARRAY['computed'::text, 'planner'::text]))");
                    table.ForeignKey(
                        name: "fk_series_plan_run",
                        column: x => x.forecast_run_id,
                        principalSchema: "forecast",
                        principalTable: "forecast_run",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Per forecast run, hub and part: the served method, sigma, lead time and policy, safety stock, reorder point and the NFR08 drivers (STAGE_8_PLAN 5.1-5.2).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_demand_forecast_interval",
                schema: "forecast",
                table: "demand_forecast",
                sql: "((lower_qty IS NULL) OR ((lower_qty >= (0)::numeric) AND (lower_qty <= upper_qty)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_demand_forecast_parts",
                schema: "forecast",
                table: "demand_forecast",
                sql: "((base_qty IS NULL) OR ((base_qty >= (0)::numeric) AND (maintenance_qty >= (0)::numeric) AND (forecast_qty = (base_qty + maintenance_qty))))");

            migrationBuilder.AddForeignKey(
                name: "fk_forecast_run_snapshot",
                schema: "forecast",
                table: "forecast_run",
                column: "planning_snapshot_id",
                principalSchema: "forecast",
                principalTable: "planning_snapshot",
                principalColumn: "id");

            migrationBuilder.SqlResource(typeof(ForecastRun).Assembly, "forecasting/0020_forecast_run.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "fk_forecast_run_snapshot",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropTable(
                name: "interval_calibration",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "series_plan",
                schema: "forecast");

            migrationBuilder.DropCheckConstraint(
                name: "ck_demand_forecast_interval",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropCheckConstraint(
                name: "ck_demand_forecast_parts",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropColumn(
                name: "planning_snapshot_id",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "series_count",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "timings",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "base_qty",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropColumn(
                name: "lower_qty",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropColumn(
                name: "maintenance_qty",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropColumn(
                name: "upper_qty",
                schema: "forecast",
                table: "demand_forecast");

            migrationBuilder.DropColumn(
                name: "sigma_choice",
                schema: "forecast",
                table: "backtest_series");

            migrationBuilder.DropColumn(
                name: "sigma_fallback",
                schema: "forecast",
                table: "backtest_series");

            migrationBuilder.AlterColumn<int>(
                name: "model_version_id",
                schema: "forecast",
                table: "forecast_run",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                comment: "Reference to forecast.ml_model_version.",
                oldClrType: typeof(int),
                oldType: "integer",
                oldNullable: true,
                oldComment: "A class version of the training the run served (every class version of a training shares its model file); NULL until the run has computed.");
        }
    }
}
