using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Training results (PR 8f1b, STAGE_8_PLAN 4.2 and 4.4): forecast_method gains naive, snaive and tsb; benchmark_result
    /// gains the backtest set (validation or test) and bias; forecast.backtest_series; promote_model decides on validation
    /// (<c>forecasting/0010</c>).
    /// </summary>
    internal partial class TrainingResults : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropPrimaryKey(
                name: "pk_benchmark_result",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed");

            migrationBuilder.AddColumn<string>(
                name: "origin_set",
                schema: "forecast",
                table: "benchmark_result",
                type: "character varying(10)",
                nullable: false,
                defaultValue: "validation",
                comment: "Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only.")
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<decimal>(
                name: "bias",
                schema: "forecast",
                table: "benchmark_result",
                type: "numeric(8,4)",
                nullable: true,
                comment: "Series-weighted scaled bias (forecast - actual over the naive scale); positive over-forecasts.")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddPrimaryKey(
                name: "pk_benchmark_result",
                schema: "forecast",
                table: "benchmark_result",
                columns: new[] { "model_version_id", "method", "demand_class_code", "origin_set" });

            migrationBuilder.CreateTable(
                name: "backtest_series",
                schema: "forecast",
                columns: table => new
                {
                    model_version_id = table.Column<int>(type: "integer", nullable: false, comment: "Model version of the series' demand class."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory hub id; no cross-module FK."),
                    group_id = table.Column<long>(type: "bigint", nullable: false, comment: "Demand key: the series' group (a part id)."),
                    demand_class_code = table.Column<string>(type: "character varying(15)", nullable: false, comment: "Demand class of the series."),
                    selected_method = table.Column<ForecastMethod>(type: "forecast.forecast_method", nullable: false, comment: "Method with the lowest mean validation RMSSE, or the class's best."),
                    by_class_fallback = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE when the series had too little history and took its class's best method."),
                    validation_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean RMSSE of the selected method on the validation origins."),
                    test_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean RMSSE of the selected method on the test origins."),
                    test_mase = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean MASE on the test origins."),
                    test_bias = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Mean scaled bias on the test origins.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_backtest_series", x => new { x.model_version_id, x.warehouse_id, x.group_id });
                    table.ForeignKey(
                        name: "fk_backtest_series_model",
                        column: x => x.model_version_id,
                        principalSchema: "forecast",
                        principalTable: "ml_model_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Per series (hub x demand key) of a training: the method chosen on the validation origins and its scores on the held-out test origins (STAGE_8_PLAN 4.2).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result",
                sql: "((origin_set)::text = ANY (ARRAY['validation'::text, 'test'::text]))");

            migrationBuilder.SqlResource(typeof(TrainingResults).Assembly, "forecasting/0010_training_results.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "backtest_series",
                schema: "forecast");

            migrationBuilder.DropPrimaryKey(
                name: "pk_benchmark_result",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.DropCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.DropColumn(
                name: "origin_set",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.DropColumn(
                name: "bias",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed");

            migrationBuilder.AddPrimaryKey(
                name: "pk_benchmark_result",
                schema: "forecast",
                table: "benchmark_result",
                columns: new[] { "model_version_id", "method", "demand_class_code" });
        }
    }
}
