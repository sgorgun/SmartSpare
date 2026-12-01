using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The stage 7 catalogue checks of <c>mart.v_data_quality</c> (#317): primary suppliers, supersession cycles and analogue
    /// links with an archived part, <c>reporting/0011</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class CatalogueDataQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(CatalogueDataQuality).Assembly, "reporting/0011_catalogue_data_quality.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
