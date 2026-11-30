using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>The change history of a purchase order (PR 7r1, STAGE_7_PLAN 14.16): <c>procurement/0021</c>, the order table on the history allow-list.</summary>
    internal partial class PurchaseOrderHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PurchaseOrderHistory).Assembly, "procurement/0021_purchase_order_history.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
