using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Pinning models (PR 8f1c, ADR 0034 amendment 4): <c>forecast.set_model_pinned</c> with Forecasting.Model.Manage
    /// (<c>forecasting/0011</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ModelPinning : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ModelPinning).Assembly, "forecasting/0011_model_pinning.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
