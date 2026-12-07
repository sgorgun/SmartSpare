using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Purchases requested by Forecasting (PR 8i, #14): <c>purchase_request</c>, one row per recommendation and the draft order
    /// its line went into, and in <c>procurement/0022</c> the PurchaseRequested consumer's function.
    /// </summary>
    internal partial class PurchaseRequests : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "purchase_request",
                schema: "procurement",
                columns: table => new
                {
                    recommendation_id = table.Column<long>(type: "bigint", nullable: false, comment: "The Forecasting recommendation; no cross-module FK."),
                    purchase_order_id = table.Column<long>(type: "bigint", nullable: false, comment: "The draft order the requested line went into."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the request.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_purchase_request", x => x.recommendation_id);
                    table.ForeignKey(
                        name: "fk_purchase_request_order",
                        column: x => x.purchase_order_id,
                        principalSchema: "procurement",
                        principalTable: "purchase_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "One row per Forecasting recommendation whose purchase was requested (#14): the draft order its line went into. Written only by procurement.fulfil_purchase_request.");

            migrationBuilder.CreateIndex(
                name: "ix_purchase_request_order",
                schema: "procurement",
                table: "purchase_request",
                column: "purchase_order_id");

            migrationBuilder.SqlResource(typeof(PurchaseRequests).Assembly, "procurement/0022_purchase_requests.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "purchase_request",
                schema: "procurement");
        }
    }
}
