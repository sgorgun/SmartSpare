using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// "Try a series" (PR 8g2d, STAGE_8_PLAN 15.36): <c>prediction_try</c> records each call of POST /predictions (who, when,
    /// weeks, class, method; never the series), written only by <c>forecast.record_prediction_try</c>, which checks
    /// Forecasting.Prediction.Try, and purged after 90 days by <c>forecast.purge_prediction_tries</c>; both in
    /// <c>forecasting/0023</c>.
    /// </summary>
    internal partial class PredictionTry : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "prediction_try",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false, comment: "Surrogate primary key.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    user_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "The user who tried the series (iam.app_user); no cross-module FK."),
                    tried_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the call."),
                    weeks = table.Column<short>(type: "smallint", nullable: false, comment: "Number of weeks of history sent (1 to 260)."),
                    demand_class_code = table.Column<string>(type: "character varying(20)", nullable: false, comment: "Demand class of the series (SBC: SMOOTH, ERRATIC, INTERMITTENT, LUMPY)."),
                    method = table.Column<ForecastMethod>(type: "forecast.forecast_method", nullable: false, comment: "The method that served the forecast."),
                    model_compared = table.Column<bool>(type: "boolean", nullable: false, comment: "Whether the model's forecast was shown beside it for comparison.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_prediction_try", x => x.id);
                    table.CheckConstraint("ck_prediction_try_class", "((demand_class_code)::text = ANY (ARRAY['SMOOTH'::text, 'ERRATIC'::text, 'INTERMITTENT'::text, 'LUMPY'::text]))");
                    table.CheckConstraint("ck_prediction_try_weeks", "((weeks >= 1) AND (weeks <= 260))");
                },
                comment: "One row per call of POST /api/v1/forecasting/predictions (8g2d): who, when, the number of weeks, the class and the method served; never the series. Written only by forecast.record_prediction_try; rows older than 90 days are purged by the forecast run.");

            migrationBuilder.CreateIndex(
                name: "ix_prediction_try_tried_at",
                schema: "forecast",
                table: "prediction_try",
                column: "tried_at");

            migrationBuilder.SqlResource(typeof(PredictionTry).Assembly, "forecasting/0023_prediction_try.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "prediction_try",
                schema: "forecast");
        }
    }
}
