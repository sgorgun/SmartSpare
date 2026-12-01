using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One part's demand in a hub x ISO week as Forecasting copies it (PR 8c1, ADR 0034 decision 1 and its amendment); written
/// only through <c>forecast.apply_demand_week</c>. The statistical series is <see cref="SaleQty"/> + <see cref="RepairQty"/>;
/// <see cref="PlannedKitQty"/> is kept for the thesis and the explanation, never added to it.
/// </summary>
internal sealed class DemandWeekCopy
{
    public short WarehouseId { get; set; }

    public DateOnly WeekStart { get; set; }

    public long PartId { get; set; }

    public decimal SaleQty { get; set; }

    public decimal RepairQty { get; set; }

    public decimal PlannedKitQty { get; set; }
}

/// <summary>The revision of each hub x week in the copy; an event applies only with a newer revision.</summary>
internal sealed class DemandWeekRevision
{
    public short WarehouseId { get; set; }

    public DateOnly WeekStart { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset AppliedAt { get; set; }
}

/// <summary>
/// <c>forecast.demand_week_copy</c> (PR 8c1), fed by Inventory's <c>DemandWeekChanged</c>. Grants and the write function:
/// <c>db/sql/forecasting/0006_demand_week_copy.sql</c>.
/// </summary>
internal sealed class DemandWeekCopyConfiguration : IEntityTypeConfiguration<DemandWeekCopy>
{
    public void Configure(EntityTypeBuilder<DemandWeekCopy> builder)
    {
        builder.ToTable("demand_week_copy", "forecast", t =>
        {
            t.HasComment("Read-only copy of Inventory's weekly demand per hub and part (ADR 0034), fed by DemandWeekChanged; the statistical series is sale + repair, planned kits come from the maintenance projection. Written only by forecast.apply_demand_week.");
            t.HasCheckConstraint("ck_demand_week_copy_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
            t.HasCheckConstraint("ck_demand_week_copy_qty", "((sale_qty >= (0)::numeric) AND (repair_qty >= (0)::numeric) AND (planned_kit_qty >= (0)::numeric))");
        });
        builder.HasKey(x => new { x.WarehouseId, x.WeekStart, x.PartId }).HasName("pk_demand_week_copy");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(0).HasColumnType("smallint").HasComment("Inventory hub id; no cross-module FK.");
        builder.Property(x => x.WeekStart).HasColumnName("week_start").HasColumnOrder(1).HasColumnType("date").HasComment("Monday of the ISO week (Europe/Vilnius).");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Inventory part id; no cross-module FK.");
        builder.Property(x => x.SaleQty).HasColumnName("sale_qty").HasColumnOrder(3).HasColumnType("numeric(14,3)").HasComment("Demand other than service issues: counter sales and imported ERP history.");
        builder.Property(x => x.RepairQty).HasColumnName("repair_qty").HasColumnOrder(4).HasColumnType("numeric(14,3)").HasComment("Service issues of repair orders and of parts added beyond a plan's kit.");
        builder.Property(x => x.PlannedKitQty).HasColumnName("planned_kit_qty").HasColumnOrder(5).HasColumnType("numeric(14,3)").HasComment("Service issues a maintenance plan's kit prescribes; never part of the statistical series.");
        builder.HasIndex(x => new { x.PartId, x.WarehouseId, x.WeekStart }).HasDatabaseName("ix_demand_week_copy_part");
    }
}

/// <summary><c>forecast.demand_week_revision</c> (PR 8c1): the newest applied revision per hub x week.</summary>
internal sealed class DemandWeekRevisionConfiguration : IEntityTypeConfiguration<DemandWeekRevision>
{
    public void Configure(EntityTypeBuilder<DemandWeekRevision> builder)
    {
        builder.ToTable("demand_week_revision", "forecast", t =>
        {
            t.HasComment("Newest DemandWeekChanged revision applied per hub x week; an older or repeated event is ignored. Written only by forecast.apply_demand_week.");
            t.HasCheckConstraint("ck_demand_week_revision_monday", "(EXTRACT(isodow FROM week_start) = (1)::numeric)");
        });
        builder.HasKey(x => new { x.WarehouseId, x.WeekStart }).HasName("pk_demand_week_revision");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(0).HasColumnType("smallint").HasComment("Inventory hub id; no cross-module FK.");
        builder.Property(x => x.WeekStart).HasColumnName("week_start").HasColumnOrder(1).HasColumnType("date").HasComment("Monday of the ISO week (Europe/Vilnius).");
        builder.Property(x => x.Revision).HasColumnName("revision").HasColumnOrder(2).HasColumnType("bigint").HasComment("Revision of the applied state.");
        builder.Property(x => x.AppliedAt).HasColumnName("applied_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the revision was applied.");
    }
}
