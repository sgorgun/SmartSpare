using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The marker of the demo dataset (#649): <c>mart.holds_demo_data()</c>, by which the KPI dashboard labels KPI-04 and
    /// KPI-05 "Demo data" (<c>reporting/0014</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class KpiDemoMarker : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(KpiDemoMarker).Assembly, "reporting/0014_kpi_demo_marker.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
