using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>No Procurement object writes Inventory's schema (ADR 0031 decision 8, MODULE_MAPPING X12, PR 7q2): <c>procurement/0020</c>, the receipt function without the movement.</summary>
    internal partial class ReceiptMovementInInventory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ReceiptMovementInInventory).Assembly, "procurement/0020_receipt_movement_in_inventory.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
