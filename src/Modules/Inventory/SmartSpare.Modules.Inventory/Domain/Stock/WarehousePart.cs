using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Domain.Stock;

/// <summary>
/// Stocking policy of a part in a warehouse (<c>inventory.warehouse_part</c>): shelf location, safety stock and
/// maximum stock. The rules equal <c>ck_warehouse_part_safety</c> and <c>ck_warehouse_part_max</c>; <c>xmin</c> is the
/// concurrency token, so two planners cannot overwrite each other's levels unnoticed. A save by a planner marks the levels
/// "set by planner" (who and when; STAGE_8_PLAN 14.2): Forecasting then uses the planner's safety stock instead of its computed
/// one, until "Revert to computed" clears the mark. The database stamps the same mark (<c>inventory/0043</c>).
/// </summary>
internal sealed class WarehousePart
{
    private WarehousePart()
    {
    }

    private WarehousePart(short warehouseId, long partId, decimal safetyStockQty, decimal? maxStockQty)
    {
        WarehouseId = warehouseId;
        PartId = partId;
        SafetyStockQty = safetyStockQty;
        MaxStockQty = maxStockQty;
        IsStocked = true;
    }

    public short WarehouseId { get; private set; }

    public long PartId { get; private set; }

    public string? BinLocation { get; private set; }

    public decimal SafetyStockQty { get; private set; }

    public decimal? MaxStockQty { get; private set; }

    public bool IsStocked { get; private set; }

    /// <summary>The account that last saved the levels, while they are marked "set by planner"; null when computed levels apply.</summary>
    public Guid? LevelsSetBy { get; private set; }

    /// <summary>When the levels were saved by <see cref="LevelsSetBy"/>.</summary>
    public DateTimeOffset? LevelsSetAt { get; private set; }

    /// <summary>Whether the planner's levels win over the computed safety stock (14.2).</summary>
    public bool IsSetByPlanner => LevelsSetBy is not null;

    /// <summary>Maintained by the <c>updated_at</c> trigger.</summary>
    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>Starts stocking a part in a hub with the given levels.</summary>
    public static Result<WarehousePart> Create(short warehouseId, long partId, decimal safetyStockQty, decimal? maxStockQty) =>
        AreValid(safetyStockQty, maxStockQty)
            ? new WarehousePart(warehouseId, partId, safetyStockQty, maxStockQty)
            : InventoryErrors.InvalidStockLevels;

    /// <summary>
    /// A planner saves the safety and maximum stock; the maximum is never below the safety stock. Every save marks the levels
    /// "set by planner" by <paramref name="savedBy"/> at <paramref name="savedAt"/>, also when the values stay the same.
    /// </summary>
    public Result ChangeStockLevels(decimal safetyStockQty, decimal? maxStockQty, Guid savedBy, DateTimeOffset savedAt)
    {
        var changed = ChangeStockLevels(safetyStockQty, maxStockQty);
        if (changed.IsSuccess)
        {
            LevelsSetBy = savedBy;
            LevelsSetAt = savedAt;
        }

        return changed;
    }

    /// <summary>Changes the safety and maximum stock; the maximum is never below the safety stock.</summary>
    public Result ChangeStockLevels(decimal safetyStockQty, decimal? maxStockQty)
    {
        if (!AreValid(safetyStockQty, maxStockQty))
        {
            return InventoryErrors.InvalidStockLevels;
        }

        SafetyStockQty = safetyStockQty;
        MaxStockQty = maxStockQty;
        return Result.Success();
    }

    /// <summary>
    /// "Revert to computed": clears the planner's mark, so Forecasting's computed safety stock applies again. The stored levels
    /// stay as they are (a donor hub still keeps them until the next save). Reverting computed levels changes nothing.
    /// </summary>
    public void RevertToComputed()
    {
        LevelsSetBy = null;
        LevelsSetAt = null;
    }

    private static bool AreValid(decimal safety, decimal? max) =>
        safety >= 0 && safety < Quantity.Limit && decimal.Round(safety, 3) == safety
        && (max is null || (max >= safety && max < Quantity.Limit && decimal.Round(max.Value, 3) == max));
}
