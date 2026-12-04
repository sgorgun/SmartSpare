using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The forecast permissions (PR 8g2a, STAGE_8_PLAN 9): Forecasting.Forecast.View, Forecasting.Run.Start and
    /// Forecasting.Policy.Edit with their default role grants (<c>identity/0032</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ForecastingPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ForecastingPermissions).Assembly, "identity/0032_forecasting_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
