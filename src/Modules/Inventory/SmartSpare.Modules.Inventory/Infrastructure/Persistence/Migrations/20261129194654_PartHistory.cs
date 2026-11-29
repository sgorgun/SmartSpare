using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The parts catalogue's history is allow-listed in <c>audit.history_table</c>, so <c>GET /parts/{id}/history</c> answers
    /// (correctness fix, STAGE_7_PLAN 12.1). SQL only; the model is unchanged.
    /// </summary>
    internal partial class PartHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PartHistory).Assembly, "inventory/0032_part_history.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
