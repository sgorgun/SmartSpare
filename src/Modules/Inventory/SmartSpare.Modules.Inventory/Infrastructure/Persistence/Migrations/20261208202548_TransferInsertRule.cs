using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// A direct transfer insert needs Inventory.Transfer.Create and must be a proposal (STAGE_9_PLAN 8 R5): <c>inventory/0047_transfer_insert_rule.sql</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class TransferInsertRule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(TransferInsertRule).Assembly, "inventory/0047_transfer_insert_rule.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
