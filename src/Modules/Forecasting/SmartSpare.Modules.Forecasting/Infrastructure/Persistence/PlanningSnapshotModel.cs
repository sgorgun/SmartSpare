using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// A planning snapshot (STAGE_8_PLAN 2.2, PR 8g1a2): when it was asked for, the moment its inputs describe, the hubs that were
/// active then (each must answer), and whether every answer arrived in time. A forecast run (8g2) uses a complete snapshot;
/// a backtest snapshot (8g1b) asks only for the maintenance projection of a past origin.
/// </summary>
internal sealed class PlanningSnapshot
{
    public long Id { get; set; }

    public DateTimeOffset AsOf { get; set; }

    public short HorizonWeeks { get; set; }

    public bool IsBacktest { get; set; }

    public short[] ExpectedHubs { get; set; } = [];

    public string Status { get; set; } = PlanningSnapshotStatuses.Awaiting;

    public DateTimeOffset RequestedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }

    public string? Missing { get; set; }
}

/// <summary>One hub's answer to a snapshot from one module: when it was captured and how many lines it had.</summary>
internal sealed class SnapshotAnswer
{
    public long SnapshotId { get; set; }

    public short WarehouseId { get; set; }

    public string Source { get; set; } = null!;

    public DateTimeOffset CapturedAt { get; set; }

    public int LineCount { get; set; }

    public DateTimeOffset AnsweredAt { get; set; }
}

/// <summary>A stocked part of a hub as Inventory reported it for a snapshot: position, levels and the planner's mark (14.2).</summary>
internal sealed class SnapshotStockInput
{
    public long SnapshotId { get; set; }

    public short WarehouseId { get; set; }

    public long PartId { get; set; }

    public decimal AvailableQty { get; set; }

    public decimal InTransitQty { get; set; }

    public decimal SafetyStockQty { get; set; }

    public decimal? MaxStockQty { get; set; }

    public bool LevelsSetByPlanner { get; set; }

    public string? LevelsSetBy { get; set; }

    public DateTimeOffset? LevelsSetAt { get; set; }
}

/// <summary>The stored values of <see cref="PlanningSnapshot.Status"/> and <see cref="SnapshotAnswer.Source"/>.</summary>
internal static class PlanningSnapshotStatuses
{
    public const string Awaiting = "awaiting";

    public const string Complete = "complete";

    public const string TimedOut = "timed_out";

    public const string Stock = "stock";

    public const string Maintenance = "maintenance";
}

/// <summary><c>forecast.planning_snapshot</c>; grants in <c>db/sql/forecasting/0015_planning_snapshot.sql</c>.</summary>
internal sealed class PlanningSnapshotConfiguration : IEntityTypeConfiguration<PlanningSnapshot>
{
    public void Configure(EntityTypeBuilder<PlanningSnapshot> builder)
    {
        builder.ToTable("planning_snapshot", "forecast", t =>
        {
            t.HasComment("A planning snapshot asked of Inventory (stock) and Fleet (maintenance) by PlanningSnapshotRequested (STAGE_8_PLAN 2.2); complete when every hub active at the request has answered, timed out after 10 minutes with the missing answers named.");
            t.HasCheckConstraint("ck_planning_snapshot_status", "status IN ('awaiting', 'complete', 'timed_out')");
            t.HasCheckConstraint("ck_planning_snapshot_finished", "(status = 'awaiting') = (finished_at IS NULL)");
            t.HasCheckConstraint("ck_planning_snapshot_missing", "(status = 'timed_out') = (missing IS NOT NULL)");
            t.HasCheckConstraint("ck_planning_snapshot_horizon", "horizon_weeks BETWEEN 1 AND 52");
        });
        builder.HasKey(x => x.Id).HasName("pk_planning_snapshot");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Snapshot id, carried by the request and every answer.");
        builder.Property(x => x.AsOf).HasColumnName("as_of").HasColumnOrder(1).HasColumnType("timestamp with time zone").HasComment("The moment the inputs describe (a past rolling origin for a backtest snapshot).");
        builder.Property(x => x.HorizonWeeks).HasColumnName("horizon_weeks").HasColumnOrder(2).HasColumnType("smallint").HasComment("Weeks the maintenance projection covers.");
        builder.Property(x => x.IsBacktest).HasColumnName("is_backtest").HasColumnOrder(3).HasColumnType("boolean").HasComment("TRUE for a backtest snapshot: maintenance only, no stock answer.");
        builder.Property(x => x.ExpectedHubs).HasColumnName("expected_hubs").HasColumnOrder(4).HasColumnType("smallint[]").HasComment("Hubs active in the warehouse copy at the request; each must answer.");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnOrder(5).HasColumnType("character varying(10)").HasComment("awaiting, complete or timed_out.");
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasComment("When the snapshot was asked for; the timeout counts from here.");
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasComment("When it was found complete or timed out.");
        builder.Property(x => x.Missing).HasColumnName("missing").HasColumnOrder(8).HasColumnType("text").HasComment("The answers still missing at the timeout, e.g. 'KLP (stock)'.");
        builder.HasIndex(x => x.RequestedAt).HasDatabaseName("ix_planning_snapshot_awaiting").HasFilter("(status = 'awaiting')");
    }
}

/// <summary><c>forecast.snapshot_answer</c>, written only by the apply functions of <c>forecasting/0015</c>.</summary>
internal sealed class SnapshotAnswerConfiguration : IEntityTypeConfiguration<SnapshotAnswer>
{
    public void Configure(EntityTypeBuilder<SnapshotAnswer> builder)
    {
        builder.ToTable("snapshot_answer", "forecast", t =>
        {
            t.HasComment("Each hub's answer to a planning snapshot per source (stock, maintenance). Written only by forecast.apply_stock_positions (and the maintenance twin of 8g1b).");
            t.HasCheckConstraint("ck_snapshot_answer_source", "source IN ('stock', 'maintenance')");
            t.HasCheckConstraint("ck_snapshot_answer_lines", "line_count >= 0");
        });
        builder.HasKey(x => new { x.SnapshotId, x.WarehouseId, x.Source }).HasName("pk_snapshot_answer");
        builder.Property(x => x.SnapshotId).HasColumnName("snapshot_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("Reference to forecast.planning_snapshot.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory warehouse id; no cross-module FK.");
        builder.Property(x => x.Source).HasColumnName("source").HasColumnOrder(2).HasColumnType("character varying(12)").HasComment("stock or maintenance.");
        builder.Property(x => x.CapturedAt).HasColumnName("captured_at").HasColumnOrder(3).HasColumnType("timestamp with time zone").HasComment("When the answering module read its data.");
        builder.Property(x => x.LineCount).HasColumnName("line_count").HasColumnOrder(4).HasColumnType("integer").HasComment("Lines in the answer.");
        builder.Property(x => x.AnsweredAt).HasColumnName("answered_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("When the answer was applied.");
        builder.HasOne<PlanningSnapshot>().WithMany().HasForeignKey(x => x.SnapshotId).HasConstraintName("fk_snapshot_answer_snapshot").OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary><c>forecast.snapshot_stock_input</c>, written only by <c>forecast.apply_stock_positions</c>.</summary>
internal sealed class SnapshotStockInputConfiguration : IEntityTypeConfiguration<SnapshotStockInput>
{
    public void Configure(EntityTypeBuilder<SnapshotStockInput> builder)
    {
        builder.ToTable("snapshot_stock_input", "forecast", t =>
            t.HasComment("Stock positions and levels per hub and part as Inventory reported them for a planning snapshot (StockPositionsCaptured, STAGE_8_PLAN 2.2); a run and its explanation use them as of the snapshot (NFR08). Written only by forecast.apply_stock_positions."));
        builder.HasKey(x => new { x.SnapshotId, x.WarehouseId, x.PartId }).HasName("pk_snapshot_stock_input");
        builder.Property(x => x.SnapshotId).HasColumnName("snapshot_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("Reference to forecast.planning_snapshot.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory warehouse id; no cross-module FK.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Inventory part id; no cross-module FK.");
        builder.Property(x => x.AvailableQty).HasColumnName("available_qty").HasColumnOrder(3).HasColumnType("numeric(12,3)").HasComment("On hand minus reserved.");
        builder.Property(x => x.InTransitQty).HasColumnName("in_transit_qty").HasColumnOrder(4).HasColumnType("numeric(12,3)").HasComment("Transfers dispatched to the hub plus open purchase receipts expected there.");
        builder.Property(x => x.SafetyStockQty).HasColumnName("safety_stock_qty").HasColumnOrder(5).HasColumnType("numeric(12,3)").HasComment("Inventory's safety stock; used only when levels_set_by_planner (14.2).");
        builder.Property(x => x.MaxStockQty).HasColumnName("max_stock_qty").HasColumnOrder(6).HasColumnType("numeric(12,3)").HasComment("Maximum stock; caps the order-up-to level whenever set.");
        builder.Property(x => x.LevelsSetByPlanner).HasColumnName("levels_set_by_planner").HasColumnOrder(7).HasColumnType("boolean").HasComment("TRUE = a planner set the levels: the manual safety stock wins over the computed one.");
        builder.Property(x => x.LevelsSetBy).HasColumnName("levels_set_by").HasColumnOrder(8).HasColumnType("character varying(200)").HasComment("The planner as named in record history (e.g. Rasa K.).");
        builder.Property(x => x.LevelsSetAt).HasColumnName("levels_set_at").HasColumnOrder(9).HasColumnType("timestamp with time zone").HasComment("When the planner set the levels.");
        builder.HasOne<PlanningSnapshot>().WithMany().HasForeignKey(x => x.SnapshotId).HasConstraintName("fk_snapshot_stock_input_snapshot").OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// One part's maintenance demand in a hub and week as Fleet reported it for a snapshot (STAGE_8_PLAN 2.3, PR 8g1b1): calibrated
/// and uncalibrated, the attach rate, projected or open-order, and the machines behind it by count and model.
/// </summary>
internal sealed class SnapshotMaintenanceInput
{
    public long SnapshotId { get; set; }

    public short WarehouseId { get; set; }

    public long PartId { get; set; }

    public DateOnly WeekStart { get; set; }

    public string Source { get; set; } = null!;

    public decimal Quantity { get; set; }

    public decimal UncalibratedQty { get; set; }

    public decimal AttachRate { get; set; }

    public int MachineCount { get; set; }

    public int[] MachineModelIds { get; set; } = [];
}

/// <summary><c>forecast.snapshot_maintenance_input</c>, written only by <c>forecast.apply_maintenance_demand</c>.</summary>
internal sealed class SnapshotMaintenanceInputConfiguration : IEntityTypeConfiguration<SnapshotMaintenanceInput>
{
    public void Configure(EntityTypeBuilder<SnapshotMaintenanceInput> builder)
    {
        builder.ToTable("snapshot_maintenance_input", "forecast", t =>
        {
            t.HasComment("Maintenance demand per hub, part and ISO week as Fleet projected it for a planning snapshot (MaintenanceDemandCaptured, STAGE_8_PLAN 2.3): the additive maintenance part of the forecast. Written only by forecast.apply_maintenance_demand.");
            t.HasCheckConstraint("ck_snapshot_maintenance_input_source", "source IN ('projected', 'open_order')");
            t.HasCheckConstraint("ck_snapshot_maintenance_input_rate", "attach_rate >= 0 AND attach_rate <= 1");
            t.HasCheckConstraint("ck_snapshot_maintenance_input_week_monday", "EXTRACT(isodow FROM week_start) = 1");
        });
        builder.HasKey(x => new { x.SnapshotId, x.WarehouseId, x.PartId, x.WeekStart, x.Source }).HasName("pk_snapshot_maintenance_input");
        builder.Property(x => x.SnapshotId).HasColumnName("snapshot_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("Reference to forecast.planning_snapshot.");
        builder.Property(x => x.WarehouseId).HasColumnName("warehouse_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Home hub of the machines; no cross-module FK.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Kit part; no cross-module FK.");
        builder.Property(x => x.WeekStart).HasColumnName("week_start").HasColumnOrder(3).HasColumnType("date").HasComment("Monday of the ISO week the services fall due in.");
        builder.Property(x => x.Source).HasColumnName("source").HasColumnOrder(4).HasColumnType("character varying(12)").HasComment("projected (plans, calibrated) or open_order (unheld kit of an open order, rate 1).");
        builder.Property(x => x.Quantity).HasColumnName("quantity").HasColumnOrder(5).HasColumnType("numeric(12,3)").HasComment("Calibrated quantity: kit x due services x attach rate.");
        builder.Property(x => x.UncalibratedQty).HasColumnName("uncalibrated_qty").HasColumnOrder(6).HasColumnType("numeric(12,3)").HasComment("Kit x due services, before the attach rate.");
        builder.Property(x => x.AttachRate).HasColumnName("attach_rate").HasColumnOrder(7).HasColumnType("numeric(5,4)").HasComment("Quantity / uncalibrated quantity (14.3).");
        builder.Property(x => x.MachineCount).HasColumnName("machine_count").HasColumnOrder(8).HasColumnType("integer").HasComment("Machines behind the line (the installed base).");
        builder.Property(x => x.MachineModelIds).HasColumnName("machine_model_ids").HasColumnOrder(9).HasColumnType("integer[]").HasComment("Fleet machine model ids behind the line; never customers.");
        builder.HasOne<PlanningSnapshot>().WithMany().HasForeignKey(x => x.SnapshotId).HasConstraintName("fk_snapshot_maintenance_input_snapshot").OnDelete(DeleteBehavior.Cascade);
    }
}
