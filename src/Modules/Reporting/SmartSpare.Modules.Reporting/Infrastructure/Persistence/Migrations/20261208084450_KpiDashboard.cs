using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The KPI dashboard's figures (PR 9b, STAGE_9_PLAN 1): <c>mart.kpi_dashboard()</c>, the database twin of
    /// <c>GET /api/v1/reporting/kpis</c> (<c>reporting/0012</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class KpiDashboard : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(KpiDashboard).Assembly, "reporting/0012_kpi_dashboard.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
