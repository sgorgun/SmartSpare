using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The forecasting model permissions (PR 8f1c, ADR 0034 amendment 4): Forecasting.Model.View and Forecasting.Model.Manage
    /// with their default role grants (<c>identity/0031</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ModelPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ModelPermissions).Assembly, "identity/0031_model_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
