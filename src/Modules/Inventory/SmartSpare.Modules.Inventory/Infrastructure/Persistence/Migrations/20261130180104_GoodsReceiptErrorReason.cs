using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>The adjustment reason GOODS_RECEIPT_ERROR for correcting a posted goods receipt (ADR 0031 decision 5, PR 7q1): <c>inventory/0036</c>.</summary>
    internal partial class GoodsReceiptErrorReason : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(GoodsReceiptErrorReason).Assembly, "inventory/0036_goods_receipt_error_reason.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
