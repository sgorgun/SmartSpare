using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Transfers and stock adjustments refuse an archived warehouse, part or adjustment reason in the database too (SS500,
    /// STAGE_7_PLAN 4.1, PR 7n1a; <c>inventory/0033</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ArchivedReferences : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ArchivedReferences).Assembly, "inventory/0033_archived_references.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
