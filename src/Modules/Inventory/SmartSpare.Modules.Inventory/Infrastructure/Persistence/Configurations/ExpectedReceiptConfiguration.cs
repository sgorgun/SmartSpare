using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Inventory.Domain.Catalog;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>inventory.expected_receipt_order</c> (X13, STAGE_7_PLAN 14.14, PR 7p2): Inventory's read-only record of each purchase
/// order it follows, with the newest revision handled. Grants and the write functions:
/// <c>db/sql/inventory/0035_expected_receipts.sql</c>.
/// </summary>
internal sealed class ExpectedReceiptOrderConfiguration : IEntityTypeConfiguration<ExpectedReceiptOrder>
{
    public void Configure(EntityTypeBuilder<ExpectedReceiptOrder> builder)
    {
        builder.ToTable("expected_receipt_order", "inventory", t =>
        {
            t.HasComment("Read-only record of the purchase orders Inventory follows, fed by Procurement's events; the newest revision wins. Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.");
            t.HasCheckConstraint("ck_expected_receipt_order_open", "NOT is_open OR (warehouse_id IS NOT NULL AND supplier_id IS NOT NULL AND refused_reason IS NULL)");
        });

        builder.HasKey(x => x.PurchaseOrderId).HasName("pk_expected_receipt_order");
        builder.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("procurement.purchase_order.id; no cross-module FK.");
        builder.Property(x => x.Number).HasColumnName("number").HasColumnOrder(1).HasColumnType("character varying(20)").HasComment("The order number, PO-YYYY-NNNNNN.");
        builder.Property(x => x.SupplierId).HasColumnName("supplier_id").HasColumnOrder(2).HasColumnType("integer").HasComment("procurement.supplier.id of a released order; no cross-module FK.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(3).HasColumnType("smallint").HasComment("The receiving hub of a released order.");
        builder.Property(x => x.ExpectedArrivalDate).HasColumnName("expected_arrival_date").HasColumnOrder(4).HasColumnType("date").HasComment("Expected arrival of a released order.");
        builder.Property(x => x.IsOpen).HasColumnName("is_open").HasColumnOrder(5).HasColumnType("boolean").HasComment("TRUE = released and its receipts expected; FALSE = returned to draft or cancelled (a tombstone).");
        builder.Property(x => x.Revision).HasColumnName("revision").HasColumnOrder(6).HasColumnType("integer").HasComment("procurement.purchase_order.revision of the newest event handled; older events are ignored (14.14 item 5).");
        builder.Property(x => x.RefusedReason).HasColumnName("refused_reason").HasColumnOrder(9).HasColumnType("character varying(300)")
            .HasComment("Why the release was refused (an archived hub), in the API's words; the order is parked, listed in inventory.v_refused_expected_receipt and monitored (ADR 0029 amendment 4).");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the row.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
    }
}

/// <summary>
/// <c>inventory.expected_receipt</c> (X13, PR 7p2): the open lines of the released purchase orders by hub and part, the
/// in-transit term of <c>inventory.fn_in_transit_qty</c> and <c>v_in_transit</c>.
/// </summary>
internal sealed class ExpectedReceiptConfiguration : IEntityTypeConfiguration<ExpectedReceipt>
{
    public void Configure(EntityTypeBuilder<ExpectedReceipt> builder)
    {
        builder.ToTable("expected_receipt", "inventory", t =>
        {
            t.HasComment("Open lines of released purchase orders by hub and part (X13). Written only by inventory.apply_purchase_order_released and apply_purchase_order_closed.");
            t.HasCheckConstraint("ck_expected_receipt_qty", "open_qty > 0");
        });

        builder.HasKey(x => x.PurchaseOrderLineId).HasName("pk_expected_receipt");
        builder.Property(x => x.PurchaseOrderLineId).HasColumnName("purchase_order_line_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("procurement.purchase_order_line.id; no cross-module FK.");
        builder.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("The order, inventory.expected_receipt_order.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(2).HasColumnType("smallint").HasComment("The receiving hub.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(3).HasColumnType("bigint").HasComment("catalog.part.id.");
        builder.Property(x => x.OpenQty).HasColumnName("open_qty").HasColumnOrder(4).HasColumnType("numeric(12,3)").HasComment("Ordered minus received, still to arrive.");
        builder.Property(x => x.ExpectedArrivalDate).HasColumnName("expected_arrival_date").HasColumnOrder(5).HasColumnType("date").HasComment("Expected arrival of the order.");

        builder.HasOne<ExpectedReceiptOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId)
            .HasConstraintName("fk_expected_receipt_order").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Part>().WithMany().HasForeignKey(x => x.PartId).HasConstraintName("fk_expected_receipt_part").OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Warehouse>().WithMany().HasForeignKey(x => x.WarehouseId).HasConstraintName("fk_expected_receipt_warehouse").OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(x => new { x.WarehouseId, x.PartId }).HasDatabaseName("ix_expected_receipt_hub_part");
        builder.HasIndex(x => x.PurchaseOrderId).HasDatabaseName("ix_expected_receipt_order");
    }
}
