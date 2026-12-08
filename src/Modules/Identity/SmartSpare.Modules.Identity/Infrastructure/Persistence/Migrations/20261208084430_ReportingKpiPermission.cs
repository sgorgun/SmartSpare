using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The KPI dashboard permission (PR 9b, STAGE_9_PLAN 1): Reporting.Kpi.View for every planning role
    /// (<c>identity/0034</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ReportingKpiPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ReportingKpiPermission).Assembly, "identity/0034_reporting_kpi_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
