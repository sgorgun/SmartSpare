using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.GoodsReceipts;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>procurement.goods_receipt</c> (ADR 0031, PR 7q1): a posted receipt, final once written. Written only by
/// <c>procurement.post_goods_receipt</c>; the number trigger and the immutability trigger:
/// <c>db/sql/procurement/0019_goods_receipts.sql</c>.
/// </summary>
internal sealed class GoodsReceiptConfiguration : IEntityTypeConfiguration<GoodsReceipt>
{
    public void Configure(EntityTypeBuilder<GoodsReceipt> builder)
    {
        builder.ToTable("goods_receipt", "procurement", t =>
        {
            t.HasComment("Goods receipt GR-YYYY-NNNNNN: what arrived from a supplier at a hub against released purchase orders. Final once posted (ADR 0031); written only by procurement.post_goods_receipt.");
            t.HasCheckConstraint("ck_goods_receipt_number", "number ~ '^GR-[0-9]{4}-[0-9]{6}$'");
        });

        builder.HasKey(x => x.Id).HasName("pk_goods_receipt");
        builder.HasIndex(x => x.Number).IsUnique().HasDatabaseName("uq_goods_receipt_number");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.Number).HasColumnName("number").HasColumnOrder(1).HasColumnType("character varying(20)").HasComment("GR-YYYY-NNNNNN, assigned by trigger.");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").HasColumnOrder(2).HasColumnType("integer").HasComment("The supplier that delivered (procurement.supplier).");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(3).HasColumnType("smallint").HasComment("The receiving hub (inventory.warehouse.id); no cross-module FK.");
        builder.Property(x => x.DeliveryNote).HasColumnName("delivery_note").HasColumnOrder(4).HasColumnType("character varying(50)").HasComment("The supplier's delivery note number, if any.");
        builder.Property(x => x.ReceivedAt).HasColumnName("received_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasComment("When the goods were received and posted.");
        builder.Property(x => x.PostedBy).HasColumnName("posted_by").HasColumnOrder(6).HasColumnType("uuid").HasComment("Who posted the receipt (iam.app_user); no cross-module FK.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of creation; the number's year.");

        builder.HasOne<Supplier>().WithMany().HasForeignKey(x => x.SupplierId).HasConstraintName("fk_goods_receipt_supplier").OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(x => x.Lines).WithOne().HasForeignKey(l => l.GoodsReceiptId).HasConstraintName("fk_goods_receipt_line_receipt").OnDelete(DeleteBehavior.Restrict);
        builder.Navigation(x => x.Lines).HasField("_lines").UsePropertyAccessMode(PropertyAccessMode.Field);
        builder.HasIndex(x => new { x.WarehouseId, x.ReceivedAt }).HasDatabaseName("ix_goods_receipt_hub");
    }
}

/// <summary><c>procurement.goods_receipt_line</c> (ADR 0031): one line per purchase-order line and receipt.</summary>
internal sealed class GoodsReceiptLineConfiguration : IEntityTypeConfiguration<GoodsReceiptLine>
{
    public void Configure(EntityTypeBuilder<GoodsReceiptLine> builder)
    {
        builder.ToTable("goods_receipt_line", "procurement", t =>
        {
            t.HasComment("A received quantity against one purchase-order line; final once posted (ADR 0031).");
            t.HasCheckConstraint("ck_goods_receipt_line_qty", "quantity > 0");
        });

        builder.HasKey(x => x.Id).HasName("pk_goods_receipt_line");
        builder.HasIndex(x => new { x.GoodsReceiptId, x.PurchaseOrderLineId }).IsUnique().HasDatabaseName("uq_goods_receipt_line_order_line");
        builder.HasIndex(x => x.PurchaseOrderLineId).HasDatabaseName("ix_goods_receipt_line_order_line");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key; the receipt line id Inventory keys its posting by (ADR 0031 decision 7).");
        builder.Property(x => x.GoodsReceiptId).HasColumnName("goods_receipt_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("The receipt.");
        builder.Property(x => x.PurchaseOrderLineId).HasColumnName("purchase_order_line_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("The purchase-order line received.");
        builder.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id").HasColumnOrder(3).HasColumnType("bigint").HasComment("The order of the line.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(4).HasColumnType("bigint").HasComment("catalog.part.id; no cross-module FK.");
        builder.Property(x => x.Quantity).HasColumnName("quantity").HasColumnOrder(5).HasColumnType("numeric(12,3)").HasComment("Quantity received, at most the open quantity of the line (SS403).");
        builder.Property(x => x.UnitCost).HasColumnName("unit_cost").HasColumnOrder(6).HasColumnType("numeric(12,2)").HasComment("The line's purchase price, the cost of the RECEIPT_PO movement.");

        builder.HasOne<PurchaseOrderLine>().WithMany().HasForeignKey(x => x.PurchaseOrderLineId).HasConstraintName("fk_goods_receipt_line_order_line").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId).HasConstraintName("fk_goods_receipt_line_order").OnDelete(DeleteBehavior.Restrict);
    }
}
