using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The purchase-order read and the approval threshold permissions (PR 7o1a, STAGE_7_PLAN 14.12), granted through
    /// <c>iam.grant_default_permission</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class PurchaseOrderPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PurchaseOrderPermissions).Assembly, "identity/0030_purchase_order_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
