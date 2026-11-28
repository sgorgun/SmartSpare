using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Inventory.Domain.Catalog;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>inventory.warehouse_route</c> as created by V016, with the archive columns of PR 7j2b. Grants without UPDATE on the pair,
/// the guard trigger and the audit: <c>db/sql/inventory/0028_warehouse_routes.sql</c>.
/// </summary>
internal sealed class WarehouseRouteConfiguration : IEntityTypeConfiguration<WarehouseRoute>
{
    public void Configure(EntityTypeBuilder<WarehouseRoute> builder)
    {
        builder.ToTable("warehouse_route", "inventory", t =>
        {
            t.HasComment("Fixed inter-depot transport matrix (M:N warehouse-warehouse): distance, transit time, cost. Used by the rebalancing engine (US10).");
            t.HasCheckConstraint("ck_warehouse_route_cost", "(transport_cost_eur >= (0)::numeric)");
            t.HasCheckConstraint("ck_warehouse_route_distance", "(distance_km > (0)::numeric)");
            t.HasCheckConstraint("ck_warehouse_route_distinct", "(from_warehouse_id <> to_warehouse_id)");
            t.HasCheckConstraint("ck_warehouse_route_transit", "((transit_hours > (0)::numeric) AND (transit_hours <= (240)::numeric))");
            t.HasCheckConstraint("ck_warehouse_route_archived", "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");
        });

        builder.HasKey(x => new { x.FromWarehouseId, x.ToWarehouseId }).HasName("pk_warehouse_route");

        builder.Property(x => x.FromWarehouseId).HasColumnName("from_warehouse_id").HasColumnOrder(0).HasColumnType("smallint").HasComment("Reference to inventory.warehouse.");
        builder.Property(x => x.ToWarehouseId).HasColumnName("to_warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Reference to inventory.warehouse.");
        builder.Property(x => x.DistanceKm).HasColumnName("distance_km").HasColumnOrder(2).HasColumnType("numeric(6,1)");
        builder.Property(x => x.TransitHours).HasColumnName("transit_hours").HasColumnOrder(3).HasColumnType("numeric(5,1)").HasComment("Planned inter-depot transport time incl. consolidation.");
        builder.Property(x => x.TransportCostEur).HasColumnName("transport_cost_eur").HasColumnOrder(4).HasColumnType("numeric(10,2)").HasComment("Cost of one inter-depot shipment (EUR).");

        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(5).HasColumnType("boolean").HasDefaultValueSql("false").ValueGeneratedNever()
            .HasComment("Archived instead of deleted: kept on transfers and history, no new transfers (SS500).");
        builder.Property(x => x.ArchivedAt).HasColumnName("archived_at").HasColumnOrder(6).HasColumnType("timestamp with time zone");
        builder.Property(x => x.ArchivedBy).HasColumnName("archived_by").HasColumnOrder(7).HasColumnType("uuid").HasComment("User who archived the route (iam.app_user).");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").ValueGeneratedOnAdd();
        builder.Property<uint>("xmin").IsRowVersion();

        builder.HasOne<Warehouse>().WithMany()
            .HasForeignKey(x => x.FromWarehouseId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_warehouse_route_from").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<Warehouse>().WithMany()
            .HasForeignKey(x => x.ToWarehouseId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_warehouse_route_to").OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => x.ToWarehouseId).HasDatabaseName("ix_warehouse_route_to");
    }
}
