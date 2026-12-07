using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Transfers requested by Forecasting (PR 8i, #14): <c>transfer_order.recommendation_id</c> (one order per recommendation),
    /// and in <c>inventory/0044</c> the reservation core shared by <c>approve_transfer</c> and <c>fulfil_transfer_request</c>,
    /// the TransferRequested consumer's function.
    /// </summary>
    internal partial class TransferRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "recommendation_id",
                schema: "inventory",
                table: "transfer_order",
                type: "bigint",
                nullable: true,
                comment: "The Forecasting recommendation this order fulfils (TransferRequested, #14); no cross-module FK; NULL for a transfer created by hand.")
                .Annotation("Relational:ColumnOrder", 16);

            migrationBuilder.CreateIndex(
                name: "ux_transfer_order_recommendation",
                schema: "inventory",
                table: "transfer_order",
                column: "recommendation_id",
                unique: true,
                filter: "(recommendation_id IS NOT NULL)");

            migrationBuilder.SqlResource(typeof(TransferRequests).Assembly, "inventory/0044_transfer_requests.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ux_transfer_order_recommendation",
                schema: "inventory",
                table: "transfer_order");

            migrationBuilder.DropColumn(
                name: "recommendation_id",
                schema: "inventory",
                table: "transfer_order");
        }
    }
}
