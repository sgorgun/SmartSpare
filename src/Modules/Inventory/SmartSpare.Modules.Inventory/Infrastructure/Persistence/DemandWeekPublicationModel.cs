using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence;

/// <summary>
/// One hub × ISO week of demand and its publication state (PR 8c1, ADR 0034 decision 1): marked dirty by the triggers on
/// demand movements, demand exceptions and planned-kit shares, and published as <c>DemandWeekChanged</c> with the next
/// revision by <c>inventory.demand-publish</c>. Written only by those triggers and <c>inventory.claim_demand_weeks</c>.
/// </summary>
internal sealed class DemandWeekPublication
{
    public short WarehouseId { get; set; }

    public DateOnly WeekStart { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset? DirtySince { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

/// <summary>
/// The part of a service order line that the maintenance plan's kit prescribes (ADR 0034 amendment, STAGE_8_PLAN 14.2),
/// recorded from <c>ServiceOrderCompleted</c> before the kit is issued. The demand of a week leaves that part of the line's
/// <c>ISSUE_SERVICE</c> out of the statistical series (planned kits); the rest is repair demand.
/// </summary>
internal sealed class ServiceLinePlan
{
    public long ServiceOrderLineId { get; set; }

    public decimal PlannedQty { get; set; }

    public DateTimeOffset RecordedAt { get; set; }
}

/// <summary>
/// The publication state of the catalogue's demand keys (PR 8c2a, ADR 0034 decision 1): one row, marked dirty by the
/// statement trigger on <c>catalog.part_analogue</c>; <c>inventory.demand-publish</c> publishes the whole non-trivial set as
/// <c>PartDemandKeysChanged</c> with the next revision. Written only by that trigger and <c>inventory.claim_demand_keys</c>.
/// </summary>
internal sealed class DemandKeyPublication
{
    public short Id { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset? DirtySince { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

/// <summary><c>inventory.demand_key_publication</c>; trigger, functions and grants in <c>db/sql/inventory/0040_demand_key_publication.sql</c>.</summary>
internal sealed class DemandKeyPublicationConfiguration : IEntityTypeConfiguration<DemandKeyPublication>
{
    public void Configure(EntityTypeBuilder<DemandKeyPublication> builder)
    {
        builder.ToTable("demand_key_publication", "inventory", t =>
        {
            t.HasComment("Publication state of the catalogue's demand keys (ADR 0034): one row, dirty since an analogue link changed; published as PartDemandKeysChanged with the next revision by inventory.demand-publish.");
            t.HasCheckConstraint("ck_demand_key_publication_single", "(id = 1)");
            t.HasCheckConstraint("ck_demand_key_publication_revision", "(revision >= 0)");
        });
        builder.HasKey(x => x.Id).HasName("pk_demand_key_publication");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Always 1: the catalogue has one set of demand keys.");
        builder.Property(x => x.Revision).HasColumnName("revision").HasColumnOrder(1).HasColumnType("bigint").HasDefaultValue(0L).HasComment("Revision of the last published set; the copy applies only a newer one.");
        builder.Property(x => x.DirtySince).HasColumnName("dirty_since").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasComment("Since when the keys have changes not yet published; NULL = published.");
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasComment("Time of the last publication.");
    }
}

/// <summary>
/// A warehouse whose routes changed and are not yet published (PR 8c2b, ADR 0034): marked by the trigger on
/// <c>inventory.warehouse_route</c>; <c>inventory.demand-publish</c> claims it and publishes the warehouse with its routes as
/// <c>WarehouseCatalogChanged</c>. Written only by that trigger and <c>inventory.claim_route_warehouses</c>.
/// </summary>
internal sealed class RoutePublication
{
    public short WarehouseId { get; set; }

    public DateTimeOffset? DirtySince { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }
}

/// <summary><c>inventory.route_publication</c>; trigger, function and grants in <c>db/sql/inventory/0041_route_publication.sql</c>.</summary>
internal sealed class RoutePublicationConfiguration : IEntityTypeConfiguration<RoutePublication>
{
    public void Configure(EntityTypeBuilder<RoutePublication> builder)
    {
        builder.ToTable("route_publication", "inventory", t =>
            t.HasComment("Warehouses whose routes changed (ADR 0034): dirty since a route of the warehouse was written; published with the warehouse as WarehouseCatalogChanged by inventory.demand-publish."));
        builder.HasKey(x => x.WarehouseId).HasName("pk_route_publication");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Origin warehouse of the changed routes.");
        builder.Property(x => x.DirtySince).HasColumnName("dirty_since").HasColumnOrder(1).HasColumnType("timestamp with time zone").HasComment("Since when the routes have changes not yet published; NULL = published.");
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasComment("Time of the last publication.");
    }
}

/// <summary><c>inventory.demand_week_publication</c>; triggers, functions and grants in <c>db/sql/inventory/0039_demand_week_publication.sql</c>.</summary>
internal sealed class DemandWeekPublicationConfiguration : IEntityTypeConfiguration<DemandWeekPublication>
{
    public void Configure(EntityTypeBuilder<DemandWeekPublication> builder)
    {
        builder.ToTable("demand_week_publication", "inventory", t =>
        {
            t.HasComment("Publication state of each hub x ISO week of demand (ADR 0034): dirty since a demand movement, an exception flag or a planned-kit share changed it; published as DemandWeekChanged with the next revision by inventory.demand-publish.");
            t.HasCheckConstraint("ck_demand_week_publication_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
            t.HasCheckConstraint("ck_demand_week_publication_revision", "(revision >= 0)");
        });
        builder.HasKey(x => new { x.WarehouseId, x.WeekStart }).HasName("pk_demand_week_publication");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(0).HasColumnType("smallint").HasComment("Hub of the week's demand.");
        builder.Property(x => x.WeekStart).HasColumnName("week_start").HasColumnOrder(1).HasColumnType("date").HasComment("Monday of the ISO week (Europe/Vilnius).");
        builder.Property(x => x.Revision).HasColumnName("revision").HasColumnOrder(2).HasColumnType("bigint").HasDefaultValue(0L).HasComment("Revision of the last published state; the copy applies only a newer one.");
        builder.Property(x => x.DirtySince).HasColumnName("dirty_since").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasComment("Since when the week has changes not yet published; NULL = published.");
        builder.Property(x => x.PublishedAt).HasColumnName("published_at").HasColumnOrder(4).HasColumnType("timestamp with time zone").HasComment("Time of the last publication.");
        builder.HasIndex(x => x.DirtySince).HasDatabaseName("ix_demand_week_publication_dirty").HasFilter("(dirty_since IS NOT NULL)");
    }
}

/// <summary><c>inventory.service_line_plan</c>; grants in <c>db/sql/inventory/0039_demand_week_publication.sql</c>.</summary>
internal sealed class ServiceLinePlanConfiguration : IEntityTypeConfiguration<ServiceLinePlan>
{
    public void Configure(EntityTypeBuilder<ServiceLinePlan> builder)
    {
        builder.ToTable("service_line_plan", "inventory", t =>
        {
            t.HasComment("Part of a service order line that the maintenance plan's kit prescribes (ADR 0034 amendment), from ServiceOrderCompleted; that part of the line's ISSUE_SERVICE is a planned kit, the rest repair demand.");
            t.HasCheckConstraint("ck_service_line_plan_qty", "(planned_qty >= (0)::numeric)");
        });
        builder.HasKey(x => x.ServiceOrderLineId).HasName("pk_service_line_plan");
        builder.Property(x => x.ServiceOrderLineId).HasColumnName("service_order_line_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("Fleet service order line; no cross-module FK.");
        builder.Property(x => x.PlannedQty).HasColumnName("planned_qty").HasColumnOrder(1).HasColumnType("numeric(12,3)").HasComment("Quantity of the line the plan's kit prescribes; 0 for a repair or a part added beyond the kit.");
        builder.Property(x => x.RecordedAt).HasColumnName("recorded_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the share was recorded.");
    }
}
