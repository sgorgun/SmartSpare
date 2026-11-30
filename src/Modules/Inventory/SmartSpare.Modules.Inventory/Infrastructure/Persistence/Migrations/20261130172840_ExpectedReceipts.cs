using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Expected receipts from Procurement's events (X13, STAGE_7_PLAN 14.14, PR 7p2): the two tables, then
    /// <c>inventory/0035</c> with the revision-gated apply functions, the parked refusal of an archived hub, the archive
    /// reason and the in-transit objects.
    /// </summary>
    internal partial class ExpectedReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "expected_receipt_order",
                schema: "inventory",
                columns: table => new
                {
                    purchase_order_id = table.Column<long>(type: "bigint", nullable: false, comment: "procurement.purchase_order.id; no cross-module FK."),
                    number = table.Column<string>(type: "character varying(20)", nullable: false, comment: "The order number, PO-YYYY-NNNNNN."),
                    supplier_id = table.Column<int>(type: "integer", nullable: true, comment: "procurement.supplier.id of a released order; no cross-module FK."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: true, comment: "The receiving hub of a released order."),
                    expected_arrival_date = table.Column<DateOnly>(type: "date", nullable: true, comment: "Expected arrival of a released order."),
                    is_open = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE = released and its receipts expected; FALSE = returned to draft or cancelled (a tombstone)."),
                    revision = table.Column<int>(type: "integer", nullable: false, comment: "procurement.purchase_order.revision of the newest event handled; older events are ignored (14.14 item 5)."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change."),
                    refused_reason = table.Column<string>(type: "character varying(300)", nullable: true, comment: "Why the release was refused (an archived hub), in the API's words; the order is parked, listed in inventory.v_refused_expected_receipt and monitored (ADR 0029 amendment 4).")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expected_receipt_order", x => x.purchase_order_id);
                    table.CheckConstraint("ck_expected_receipt_order_open", "NOT is_open OR (warehouse_id IS NOT NULL AND supplier_id IS NOT NULL AND refused_reason IS NULL)");
                },
                comment: "Read-only record of the purchase orders Inventory follows, fed by Procurement's events; the newest revision wins. Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.");

            migrationBuilder.CreateTable(
                name: "expected_receipt",
                schema: "inventory",
                columns: table => new
                {
                    purchase_order_line_id = table.Column<long>(type: "bigint", nullable: false, comment: "procurement.purchase_order_line.id; no cross-module FK."),
                    purchase_order_id = table.Column<long>(type: "bigint", nullable: false, comment: "The order, inventory.expected_receipt_order."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "The receiving hub."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "catalog.part.id."),
                    open_qty = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Ordered minus received, still to arrive."),
                    expected_arrival_date = table.Column<DateOnly>(type: "date", nullable: true, comment: "Expected arrival of the order.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_expected_receipt", x => x.purchase_order_line_id);
                    table.CheckConstraint("ck_expected_receipt_qty", "open_qty > 0");
                    table.ForeignKey(
                        name: "fk_expected_receipt_order",
                        column: x => x.purchase_order_id,
                        principalSchema: "inventory",
                        principalTable: "expected_receipt_order",
                        principalColumn: "purchase_order_id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "fk_expected_receipt_part",
                        column: x => x.part_id,
                        principalSchema: "catalog",
                        principalTable: "part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_expected_receipt_warehouse",
                        column: x => x.warehouse_id,
                        principalSchema: "inventory",
                        principalTable: "warehouse",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "Open lines of released purchase orders by hub and part (X13). Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.");

            migrationBuilder.CreateIndex(
                name: "ix_expected_receipt_hub_part",
                schema: "inventory",
                table: "expected_receipt",
                columns: new[] { "warehouse_id", "part_id" });

            migrationBuilder.CreateIndex(
                name: "ix_expected_receipt_order",
                schema: "inventory",
                table: "expected_receipt",
                column: "purchase_order_id");

            migrationBuilder.SqlResource(typeof(ExpectedReceipts).Assembly, "inventory/0035_expected_receipts.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "expected_receipt",
                schema: "inventory");

            migrationBuilder.DropTable(
                name: "expected_receipt_order",
                schema: "inventory");
        }
    }
}
