using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The order revision and received goods (STAGE_7_PLAN 14.14, PR 7p1): the column, then <c>procurement/0018</c> with the
    /// trigger that raises it on every status change, return to draft refused after a receipt, and cancelling a partially
    /// received order.
    /// </summary>
    internal partial class PurchaseOrderRevision : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "revision",
                schema: "procurement",
                table: "purchase_order",
                type: "integer",
                nullable: false,
                defaultValue: 0,
                comment: "Raised by every status change (trg_po_revision); carried by every purchase-order event so Inventory applies only newer ones (STAGE_7_PLAN 14.14).")
                .Annotation("Relational:ColumnOrder", 22);

            migrationBuilder.SqlResource(typeof(PurchaseOrderRevision).Assembly, "procurement/0018_purchase_order_revision.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "revision",
                schema: "procurement",
                table: "purchase_order");
        }
    }
}
