using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>Goods receipts as a final document (ADR 0031, PR 7q1): the two tables, then <c>procurement/0019</c> with the number and finality triggers, the one write path <c>post_goods_receipt</c>, receipts raising the order revision, and the old receive function dropped.</summary>
    internal partial class GoodsReceipts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "goods_receipt",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false, comment: "Surrogate primary key.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    number = table.Column<string>(type: "character varying(20)", nullable: false, comment: "GR-YYYY-NNNNNN, assigned by trigger."),
                    supplier_id = table.Column<int>(type: "integer", nullable: false, comment: "The supplier that delivered (procurement.supplier)."),
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "The receiving hub (inventory.warehouse.id); no cross-module FK."),
                    delivery_note = table.Column<string>(type: "character varying(50)", nullable: true, comment: "The supplier's delivery note number, if any."),
                    received_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "When the goods were received and posted."),
                    posted_by = table.Column<Guid>(type: "uuid", nullable: false, comment: "Who posted the receipt (iam.app_user); no cross-module FK."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of creation; the number's year.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt", x => x.id);
                    table.CheckConstraint("ck_goods_receipt_number", "number ~ '^GR-[0-9]{4}-[0-9]{6}$'");
                    table.ForeignKey(
                        name: "fk_goods_receipt_supplier",
                        column: x => x.supplier_id,
                        principalSchema: "procurement",
                        principalTable: "supplier",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "Goods receipt GR-YYYY-NNNNNN: what arrived from a supplier at a hub against released purchase orders. Final once posted (ADR 0031); written only by procurement.post_goods_receipt.");

            migrationBuilder.CreateTable(
                name: "goods_receipt_line",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false, comment: "Surrogate primary key; the receipt line id Inventory keys its posting by (ADR 0031 decision 7).")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    goods_receipt_id = table.Column<long>(type: "bigint", nullable: false, comment: "The receipt."),
                    purchase_order_line_id = table.Column<long>(type: "bigint", nullable: false, comment: "The purchase-order line received."),
                    purchase_order_id = table.Column<long>(type: "bigint", nullable: false, comment: "The order of the line."),
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "catalog.part.id; no cross-module FK."),
                    quantity = table.Column<decimal>(type: "numeric(12,3)", nullable: false, comment: "Quantity received, at most the open quantity of the line (SS403)."),
                    unit_cost = table.Column<decimal>(type: "numeric(12,2)", nullable: false, comment: "The line's purchase price, the cost of the RECEIPT_PO movement.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_goods_receipt_line", x => x.id);
                    table.CheckConstraint("ck_goods_receipt_line_qty", "quantity > 0");
                    table.ForeignKey(
                        name: "fk_goods_receipt_line_order",
                        column: x => x.purchase_order_id,
                        principalSchema: "procurement",
                        principalTable: "purchase_order",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_line_order_line",
                        column: x => x.purchase_order_line_id,
                        principalSchema: "procurement",
                        principalTable: "purchase_order_line",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_goods_receipt_line_receipt",
                        column: x => x.goods_receipt_id,
                        principalSchema: "procurement",
                        principalTable: "goods_receipt",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "A received quantity against one purchase-order line; final once posted (ADR 0031).");

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_hub",
                schema: "procurement",
                table: "goods_receipt",
                columns: new[] { "warehouse_id", "received_at" });

            migrationBuilder.CreateIndex(
                name: "uq_goods_receipt_number",
                schema: "procurement",
                table: "goods_receipt",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_goods_receipt_line_order_line",
                schema: "procurement",
                table: "goods_receipt_line",
                column: "purchase_order_line_id");

            migrationBuilder.CreateIndex(
                name: "uq_goods_receipt_line_order_line",
                schema: "procurement",
                table: "goods_receipt_line",
                columns: new[] { "goods_receipt_id", "purchase_order_line_id" },
                unique: true);

            migrationBuilder.SqlResource(typeof(GoodsReceipts).Assembly, "procurement/0019_goods_receipts.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "goods_receipt_line",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "goods_receipt",
                schema: "procurement");
        }
    }
}
