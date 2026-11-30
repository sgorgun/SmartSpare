using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The steps after submit (STAGE_7_PLAN 5.1 and 14.12, PR 7o2): return to draft, export of a released order only, and
    /// the order's row version for If-Match; <c>procurement/0017</c>. The model gains only the row version.
    /// </summary>
    internal partial class PurchaseOrderSteps : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PurchaseOrderSteps).Assembly, "procurement/0017_purchase_order_steps.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
