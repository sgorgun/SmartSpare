using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// A direct purchase order insert needs Procurement.PurchaseOrder.Create and is a draft of the session user (STAGE_9_PLAN 8 R5): <c>procurement/0023_purchase_order_insert_rule.sql</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class PurchaseOrderInsertRule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PurchaseOrderInsertRule).Assembly, "procurement/0023_purchase_order_insert_rule.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
