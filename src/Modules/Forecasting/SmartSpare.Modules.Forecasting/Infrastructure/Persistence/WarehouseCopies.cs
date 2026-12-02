using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// A warehouse as Forecasting copies it (PR 8c2b, ADR 0034, MODULE_MAPPING X17): archived hubs are not planned. Written only
/// through <c>forecast.apply_warehouses</c>, newest event per warehouse wins; <see cref="RoutesOccurredAt"/> gates the
/// routes separately, because only some events state them.
/// </summary>
internal sealed class WarehouseCopy
{
    public short WarehouseId { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public bool IsCentralHub { get; set; }

    public bool IsArchived { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset? RoutesOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>An active route as Forecasting copies it: transfer candidates for recommendations (≤ 24 h, cheapest).</summary>
internal sealed class RouteCopy
{
    public short FromWarehouseId { get; set; }

    public short ToWarehouseId { get; set; }

    public decimal DistanceKm { get; set; }

    public decimal TransitHours { get; set; }

    public decimal TransportCostEur { get; set; }
}

/// <summary><c>forecast.warehouse_copy</c> (PR 8c2b), fed by <c>WarehouseCatalogChanged</c>; SQL in <c>db/sql/forecasting/0008_warehouse_copies.sql</c>.</summary>
internal sealed class WarehouseCopyConfiguration : IEntityTypeConfiguration<WarehouseCopy>
{
    public void Configure(EntityTypeBuilder<WarehouseCopy> builder)
    {
        builder.ToTable("warehouse_copy", "forecast", t =>
            t.HasComment("Read-only copy of Inventory's warehouses (ADR 0034, X17), fed by WarehouseCatalogChanged, newest event per warehouse wins; routes_occurred_at gates the routes, which only some events state. Written only by forecast.apply_warehouses."));
        builder.HasKey(x => x.WarehouseId).HasName("pk_warehouse_copy");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Inventory warehouse id; no cross-module FK.");
        builder.Property(x => x.Code).HasColumnName("code").HasColumnOrder(1).HasColumnType("character varying(10)").HasComment("Warehouse code.");
        builder.Property(x => x.Name).HasColumnName("name").HasColumnOrder(2).HasColumnType("character varying(120)").HasComment("Warehouse name.");
        builder.Property(x => x.IsCentralHub).HasColumnName("is_central_hub").HasColumnOrder(3).HasColumnType("boolean").HasComment("TRUE for the central hub.");
        builder.Property(x => x.IsArchived).HasColumnName("is_archived").HasColumnOrder(4).HasColumnType("boolean").HasComment("TRUE = archived; not planned.");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the warehouse fields; older events are ignored.");
        builder.Property(x => x.RoutesOccurredAt).HasColumnName("routes_occurred_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event that wrote the routes; NULL = none stated yet.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time of the last change.");
    }
}

/// <summary><c>forecast.route_copy</c> (PR 8c2b), the routes stated by <c>WarehouseCatalogChanged</c>; SQL in <c>db/sql/forecasting/0008_warehouse_copies.sql</c>.</summary>
internal sealed class RouteCopyConfiguration : IEntityTypeConfiguration<RouteCopy>
{
    public void Configure(EntityTypeBuilder<RouteCopy> builder)
    {
        builder.ToTable("route_copy", "forecast", t =>
            t.HasComment("Read-only copy of Inventory's active routes (ADR 0034), replaced per origin warehouse by an event that states them. Written only by forecast.apply_warehouses."));
        builder.HasKey(x => new { x.FromWarehouseId, x.ToWarehouseId }).HasName("pk_route_copy");
        builder.Property(x => x.FromWarehouseId).HasColumnName("from_warehouse_id").HasColumnOrder(0).HasColumnType("smallint").HasComment("Origin warehouse.");
        builder.Property(x => x.ToWarehouseId).HasColumnName("to_warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Destination warehouse.");
        builder.Property(x => x.DistanceKm).HasColumnName("distance_km").HasColumnOrder(2).HasColumnType("numeric(6,1)").HasComment("Road distance in km.");
        builder.Property(x => x.TransitHours).HasColumnName("transit_hours").HasColumnOrder(3).HasColumnType("numeric(5,1)").HasComment("Transit time in hours.");
        builder.Property(x => x.TransportCostEur).HasColumnName("transport_cost_eur").HasColumnOrder(4).HasColumnType("numeric(10,2)").HasComment("Transport cost per shipment in EUR.");
    }
}
