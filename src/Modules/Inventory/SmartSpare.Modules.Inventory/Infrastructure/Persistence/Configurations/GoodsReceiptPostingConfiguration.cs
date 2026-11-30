using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Inventory.Domain.Catalog;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>inventory.goods_receipt_posting</c> (ADR 0031 decision 7, PR 7q2): one row per posted goods-receipt line, keyed by
/// the receipt line id, so one receipt line gives exactly one <c>RECEIPT_PO</c> movement. The ledger is partitioned by
/// date, so a unique key there would have to include the date; this table gives the guarantee. Grants and the write
/// function: <c>db/sql/inventory/0037_goods_receipt_posting.sql</c>.
/// </summary>
internal sealed class GoodsReceiptPostingConfiguration : IEntityTypeConfiguration<GoodsReceiptPosting>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptPosting> builder)
    {
        builder.ToTable("goods_receipt_posting", "inventory", t =>
        {
            t.HasComment("One row per goods-receipt line posted into stock; its key makes a second RECEIPT_PO for the line impossible (ADR 0031). Written only by inventory.post_goods_receipt.");
            t.HasCheckConstraint("ck_goods_receipt_posting_qty", "quantity > 0");
        });

        builder.HasKey(x => x.GoodsReceiptLineId).HasName("pk_goods_receipt_posting");
        builder.Property(x => x.GoodsReceiptLineId).HasColumnName("goods_receipt_line_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("procurement.goods_receipt_line.id; no cross-module FK.");
        builder.Property(x => x.GoodsReceiptId).HasColumnName("goods_receipt_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("procurement.goods_receipt.id; no cross-module FK.");
        builder.Property(x => x.ReceiptNumber).HasColumnName("receipt_number").HasColumnOrder(2).HasColumnType("character varying(20)").HasComment("GR-YYYY-NNNNNN, the movement's document reference.");
        builder.Property(x => x.PurchaseOrderLineId).HasColumnName("purchase_order_line_id").HasColumnOrder(3).HasColumnType("bigint").HasComment("procurement.purchase_order_line.id, the movement's lineage.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(4).HasColumnType("smallint").HasComment("The receiving hub.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(5).HasColumnType("bigint").HasComment("The part received.");
        builder.Property(x => x.Quantity).HasColumnName("quantity").HasColumnOrder(6).HasColumnType("numeric(12,3)").HasComment("Quantity received and moved into stock.");
        builder.Property(x => x.UnitCost).HasColumnName("unit_cost").HasColumnOrder(7).HasColumnType("numeric(12,2)").HasComment("The purchase price, the movement's cost.");
        builder.Property(x => x.MovementOccurredAt).HasColumnName("movement_occurred_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasComment("occurred_at of the RECEIPT_PO movement (the ledger's partition key).");
        builder.Property(x => x.PostedAt).HasColumnName("posted_at").HasColumnOrder(9).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("When Inventory posted the line.");

        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).HasConstraintName("fk_goods_receipt_posting_warehouse").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).HasConstraintName("fk_goods_receipt_posting_part").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => x.GoodsReceiptId).HasDatabaseName("ix_goods_receipt_posting_receipt");
    }
}
