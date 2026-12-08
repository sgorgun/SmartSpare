using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The database twin of a stock adjustment's permission and hub (STAGE_9_PLAN 8 R4): a row trigger on the ledger checks
    /// Inventory.Stock.Adjust and the hub for a direct adjustment and refuses any other directly inserted movement type
    /// (<c>inventory/0045</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class LedgerWritePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(LedgerWritePermission).Assembly, "inventory/0045_ledger_write_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
