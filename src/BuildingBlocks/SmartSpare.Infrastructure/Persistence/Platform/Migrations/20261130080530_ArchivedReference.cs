using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>
    /// One sentence for an archived reference (STAGE_7_PLAN 4.1, PR 7n1): <c>util.raise_archived_reference</c>, the SQL twin of
    /// <c>CatalogErrors.ArchivedReference</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class ArchivedReference : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ArchivedReference).Assembly, "platform/0012_archived_reference.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
