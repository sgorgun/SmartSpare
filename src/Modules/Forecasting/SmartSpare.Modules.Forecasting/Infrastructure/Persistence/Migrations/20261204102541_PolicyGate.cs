using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The gate on the served policy (ADR 0034 amendment 6): <c>forecast.policy_gate</c>, <c>backtest_series.fallback_method</c>,
    /// the <c>nested</c> origin set of <c>benchmark_result</c>; grants and <c>forecast.promote_policy</c> in <c>forecasting/0019</c>.
    /// </summary>
    internal partial class PolicyGate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.AlterColumn<string>(
                name: "origin_set",
                schema: "forecast",
                table: "benchmark_result",
                type: "character varying(10)",
                nullable: false,
                defaultValue: "validation",
                comment: "Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only; nested = origins 5-6, where the served policy chosen on 1-4 is judged (ADR 0034 amendment 6).",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldDefaultValue: "validation",
                oldComment: "Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only.");

            migrationBuilder.AddColumn<ForecastMethod>(
                name: "fallback_method",
                schema: "forecast",
                table: "backtest_series",
                type: "forecast.forecast_method",
                nullable: true,
                comment: "Best of the eight baselines on the validation origins: what the series serves when its class fails the gate on the served policy (ADR 0034 amendment 6).")
                .Annotation("Relational:ColumnOrder", 10);

            migrationBuilder.CreateTable(
                name: "policy_gate",
                schema: "forecast",
                columns: table => new
                {
                    model_version_id = table.Column<int>(type: "integer", nullable: false, comment: "The class version the gate decides."),
                    series_count = table.Column<int>(type: "integer", nullable: false, comment: "Series of the class scored on origins 5-6: the base of the policy's figure (two origins of 12 weeks each)."),
                    policy_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: false, comment: "Mean RMSSE on origins 5-6 of each series' method chosen on origins 1-4."),
                    served_share = table.Column<decimal>(type: "numeric(5,4)", nullable: false, comment: "Share of the class's series whose method chosen on origins 1-6 uses the model (alone or in the TSB + model mean): served after a pass."),
                    benchmark_method = table.Column<ForecastMethod>(type: "forecast.forecast_method", nullable: true, comment: "The best of the BA's five on origins 5-6 (set by promote_policy)."),
                    benchmark_rmsse = table.Column<decimal>(type: "numeric(10,4)", nullable: true, comment: "Its mean RMSSE on origins 5-6 (set by promote_policy)."),
                    passed = table.Column<bool>(type: "boolean", nullable: true, comment: "TRUE when the policy is at least 10 % below the benchmark: the class serves each series' choice; else each series' best baseline."),
                    model_passed = table.Column<bool>(type: "boolean", nullable: true, comment: "The standalone model's own gate on validation origins 1-6 (the rule of promote_model), information only.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_policy_gate", x => x.model_version_id);
                    table.CheckConstraint("ck_policy_gate_decided", "((passed IS NULL) = (benchmark_rmsse IS NULL))");
                    table.CheckConstraint("ck_policy_gate_rmsse", "((policy_rmsse >= (0)::numeric) AND ((benchmark_rmsse IS NULL) OR (benchmark_rmsse >= (0)::numeric)))");
                    table.CheckConstraint("ck_policy_gate_series", "(series_count > 0)");
                    table.CheckConstraint("ck_policy_gate_share", "((served_share >= (0)::numeric) AND (served_share <= (1)::numeric))");
                    table.ForeignKey(
                        name: "fk_policy_gate_model",
                        column: x => x.model_version_id,
                        principalSchema: "forecast",
                        principalTable: "ml_model_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "The gate on the served per-series policy of a class version (ADR 0034 amendment 6): chosen on validation origins 1-4, judged on 5-6 against the best of the BA's five.");

            migrationBuilder.AddCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result",
                sql: "((origin_set)::text = ANY (ARRAY['validation'::text, 'test'::text, 'nested'::text]))");

            migrationBuilder.SqlResource(typeof(PolicyGate).Assembly, "forecasting/0019_policy_gate.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "policy_gate",
                schema: "forecast");

            migrationBuilder.DropCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result");

            migrationBuilder.DropColumn(
                name: "fallback_method",
                schema: "forecast",
                table: "backtest_series");

            migrationBuilder.AlterColumn<string>(
                name: "origin_set",
                schema: "forecast",
                table: "benchmark_result",
                type: "character varying(10)",
                nullable: false,
                defaultValue: "validation",
                comment: "Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only.",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldDefaultValue: "validation",
                oldComment: "Backtest set of the figures (STAGE_8_PLAN 4.2): validation = origins 1-6, where choices are made; test = origins 7-8, reported only; nested = origins 5-6, where the served policy chosen on 1-4 is judged (ADR 0034 amendment 6).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_benchmark_result_origin_set",
                schema: "forecast",
                table: "benchmark_result",
                sql: "((origin_set)::text = ANY (ARRAY['validation'::text, 'test'::text]))");
        }
    }
}
