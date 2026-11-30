using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>RECEIPT_PO from GoodsReceiptPosted (ADR 0031, PR 7q2): the posting table, then <c>inventory/0037</c> with <c>inventory.post_goods_receipt</c>, one movement per receipt line.</summary>
    internal partial class GoodsReceiptPosting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "goods_receipt_posting",
                schema: "inventory",
                columns: table => new
                {
                    goods_receipt_line_id = table.Column<long>(type: "bigint", nullable: false, comment: "procurement.goods_receipt_line.id; no cross-module FK."),
                    goods_receipt_id = table.Column<long>(type: "bigint", nullable: false, comment: "procurement.goods_receipt.id; no cross-module FK."),
                    receipt_number = table.Column<string>(type: "character varying(20)", nullable: false, comment: "GR-YYYY-NNNNNN, the movement's document reference."),
                    purchase_order_line_id = table.Column<long>(type: "bigint", nullable: false, comment: "procurement.purchase_order_line.id, the movement's lineage."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "The receiving hub."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "The part received."),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Quantity received and moved into stock."),
                    unit_cost = table.Column<decimal>(type: "numeric(12,2)", nullable: false, comment: "The purchase price, the movement's cost."),
                    movement_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "occurred_at of the RECEIPT_PO movement (the ledger's partition key)."),
                    posted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "When Inventory posted the line.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt_posting", x => x.goods_receipt_line_id);
                    table.CheckConstraint("ck_goods_receipt_posting_qty", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_goods_receipt_posting_part",
                        column: x => x.part_id,
                        principalSchema: "catalog",
                        principalTable: "part",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_posting_warehouse",
                        column: x => x.warehouse_id,
                        principalSchema: "inventory",
                        principalTable: "warehouse",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "One row per goods-receipt line posted into stock; its key makes a second RECEIPT_PO for the line impossible (ADR 0031). Written only by inventory.post_goods_receipt.");

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_posting_receipt",
                schema: "inventory",
                table: "goods_receipt_posting",
                column: "goods_receipt_id");

            migrationBuilder.SqlResource(typeof(GoodsReceiptPosting).Assembly, "inventory/0037_goods_receipt_posting.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "goods_receipt_posting",
                schema: "inventory");
        }
    }
}
