using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Service orders refuse a decommissioned machine, an archived customer and an inactive part in the database too, and the
    /// archived-work sentence is the shared one (SS102, SS500; STAGE_7_PLAN 4.1, 14.10, PR 7n1b; <c>fleet/0023</c>). SQL only;
    /// the model is unchanged.
    /// </summary>
    internal partial class ArchivedReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ArchivedReferences).Assembly, "fleet/0023_archived_references.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
