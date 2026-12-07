using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence;

/// <summary>
/// A purchase request of a Forecasting recommendation (#14, STAGE_8_PLAN 6) and the draft order its line went into: one row per
/// recommendation, so a redelivered <c>PurchaseRequested</c> never adds the line twice. Written only by
/// <c>procurement.fulfil_purchase_request</c>.
/// </summary>
internal sealed class PurchaseRequestRow
{
    public long RecommendationId { get; set; }

    public long PurchaseOrderId { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

/// <summary><c>procurement.purchase_request</c>; its function and grants in <c>db/sql/procurement/0022_purchase_requests.sql</c>.</summary>
internal sealed class PurchaseRequestConfiguration : IEntityTypeConfiguration<PurchaseRequestRow>
{
    public void Configure(EntityTypeBuilder<PurchaseRequestRow> builder)
    {
        builder.ToTable("purchase_request", "procurement", t =>
            t.HasComment("One row per Forecasting recommendation whose purchase was requested (#14): the draft order its line went into. Written only by procurement.fulfil_purchase_request."));
        builder.HasKey(x => x.RecommendationId).HasName("pk_purchase_request");
        builder.Property(x => x.RecommendationId).HasColumnName("recommendation_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever()
            .HasComment("The Forecasting recommendation; no cross-module FK.");
        builder.Property(x => x.PurchaseOrderId).HasColumnName("purchase_order_id").HasColumnOrder(1).HasColumnType("bigint")
            .HasComment("The draft order the requested line went into.");
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time of the request.");
        builder.HasOne<PurchaseOrder>().WithMany().HasForeignKey(x => x.PurchaseOrderId)
            .HasConstraintName("fk_purchase_request_order").OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.PurchaseOrderId).HasDatabaseName("ix_purchase_request_order");
    }
}
