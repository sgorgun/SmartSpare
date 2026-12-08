using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The counter sale through the stock ledger, inventory.record_counter_sale (PR 9e, STAGE_9_PLAN 4, #479): <c>inventory/0046_counter_sale.sql</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class CounterSale : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(CounterSale).Assembly, "inventory/0046_counter_sale.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
