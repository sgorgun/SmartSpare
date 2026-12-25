using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// KPI-04's decisions by mode (#657): <c>mart.v_kpi_decision_modes</c> (<c>reporting/0015</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class KpiDecisionModes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(KpiDecisionModes).Assembly, "reporting/0015_kpi_decision_modes.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
