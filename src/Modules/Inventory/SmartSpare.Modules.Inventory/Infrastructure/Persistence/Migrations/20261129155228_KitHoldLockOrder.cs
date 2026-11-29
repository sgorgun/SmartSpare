using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The expiry and release of kit holds lock the stock balances first, in (part_id, warehouse_id) order, as every kit
    /// function does, so the expiry job racing a completion cannot deadlock (integrity fix, STAGE_7_PLAN 12.1). SQL only; the
    /// model is unchanged.
    /// </summary>
    internal partial class KitHoldLockOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(KitHoldLockOrder).Assembly, "inventory/0031_kit_hold_lock_order.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
