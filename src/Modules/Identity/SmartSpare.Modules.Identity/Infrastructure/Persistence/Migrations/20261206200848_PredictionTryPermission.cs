using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The "try a series" permission (PR 8g2d, STAGE_8_PLAN 15.11): Forecasting.Prediction.Try for administrators and planners
    /// (<c>identity/0033</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class PredictionTryPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PredictionTryPermission).Assembly, "identity/0033_prediction_try_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
