using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Inventory;

/// <summary>A stock position with its open reservations and latest movements.</summary>
[Description("A stock position with its open reservations and latest movements.")]
public sealed record StockPositionDetails(
    [property: Description("The overview row of the position.")] StockRow Stock,
    [property: Description("Shelf location in the hub.")] string? BinLocation,
    [property: Description("Concurrency version of the stocking policy; send it as If-Match when changing the levels.")] string Version,
    [property: Description("Open (soft or firm) reservations, oldest first.")] IReadOnlyList<ReservationSummary> Reservations,
    [property: Description("The latest 20 ledger movements, newest first.")] IReadOnlyList<MovementRow> RecentMovements,
    [property: Description("Why the position cannot be adjusted, or null: the hub or the part is archived (PR 7n2a; a stock adjustment would be refused with 422 SS500).")] string? AdjustBlockedBy = null,
    [property: Description("Whether a planner set the levels: forecasting then uses this safety stock instead of its computed one, until \"Revert to computed\" (PR 8g1a1).")] bool LevelsSetByPlanner = false,
    [property: Description("The colleague who set the levels, e.g. Rasa K.; null when the computed safety stock applies.")] string? LevelsSetBy = null,
    [property: Description("When the planner set the levels; null when the computed safety stock applies.")] DateTimeOffset? LevelsSetAt = null);

/// <summary>An open stock hold.</summary>
[Description("An open stock hold.")]
public sealed record ReservationSummary(
    [property: Description("Reservation id.")] long Id,
    [property: Description("Held quantity.")] decimal Quantity,
    [property: Description("soft or firm.")] string Status,
    [property: Description("End of a soft hold.")] DateTimeOffset? ExpiresAt,
    [property: Description("Transfer order that holds the stock, if any.")] long? TransferOrderId,
    [property: Description("Number of that transfer order.")] string? TransferOrderNumber,
    [property: Description("Service order line that holds the stock, if any.")] long? ServiceOrderLineId,
    [property: Description("When the hold was placed.")] DateTimeOffset CreatedAt);

/// <summary>A row of the stock ledger.</summary>
[Description("A row of the stock ledger.")]
public sealed record MovementRow(
    [property: Description("Movement id.")] long Id,
    [property: Description("When the movement happened.")] DateTimeOffset OccurredAt,
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Hub code.")] string WarehouseCode,
    [property: Description("Part id.")] long PartId,
    [property: Description("Manufacturer part number.")] string OemPartNumber,
    [property: Description("Movement type code, for example TRANSFER_OUT.")] string MovementType,
    [property: Description("Signed effect on the on-hand stock (zero for imported historical demand).")] decimal Quantity,
    [property: Description("Source document: transfer number, external reference or import batch.")] string? Document,
    [property: Description("Note of an adjustment.")] string? Note);

/// <summary>Limits of the movement ledger query.</summary>
public static class MovementSearch
{
    public const int DefaultPageSize = 50;

    public const int MaxPageSize = 200;

    /// <summary>Without <c>from</c>, the ledger shows this many days back.</summary>
    public const int DefaultDays = 90;
}

/// <summary>New safety and maximum stock of a part in a hub.</summary>
[Description("New safety and maximum stock of a part in a hub.")]
public sealed record ChangeStockLevelsRequest(
    [property: Description("Safety stock, zero or more.")] decimal SafetyStock,
    [property: Description("Maximum stock, not below the safety stock; empty for no maximum.")] decimal? MaxStock);

public sealed class ChangeStockLevelsRequestValidator : AbstractValidator<ChangeStockLevelsRequest>
{
    public ChangeStockLevelsRequestValidator()
    {
        RuleFor(r => r.SafetyStock).GreaterThanOrEqualTo(0).LessThan(InventoryLimits.MaxQuantity).PrecisionScale(12, 3, true);
        RuleFor(r => r.MaxStock).GreaterThanOrEqualTo(r => r.SafetyStock).WithMessage("Maximum stock must not be below the safety stock.")
            .LessThan(InventoryLimits.MaxQuantity).PrecisionScale(12, 3, true).When(r => r.MaxStock is not null);
    }
}

/// <summary>A stock count correction in a hub.</summary>
[Description("A stock count correction in a hub.")]
public sealed record StockAdjustmentRequest(
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Part id.")] long PartId,
    [property: Description("Signed correction: positive for a surplus, negative for a shortage or scrap.")] decimal Quantity,
    [property: Description("Adjustment reason id (an active reason that allows this direction).")] short ReasonId,
    [property: Description("Details; required when the reason says so.")] string? Note);

public sealed class StockAdjustmentRequestValidator : AbstractValidator<StockAdjustmentRequest>
{
    public StockAdjustmentRequestValidator()
    {
        RuleFor(r => r.WarehouseId).GreaterThan((short)0).WithMessage("Choose a hub.");
        RuleFor(r => r.PartId).GreaterThan(0).WithMessage("Choose a part.");
        RuleFor(r => r.Quantity).NotEqual(0).WithMessage("Enter a correction above or below zero.").ExclusiveBetween(-InventoryLimits.MaxQuantity, InventoryLimits.MaxQuantity)
            .PrecisionScale(12, 3, true).WithName("Correction");
        RuleFor(r => r.ReasonId).GreaterThan((short)0).WithMessage("Choose an adjustment reason.");
        RuleFor(r => r.Note).MaximumLength(InventoryLimits.MaxNoteLength);
    }
}

/// <summary>A stock movement that was posted.</summary>
[Description("A stock movement that was posted.")]
public sealed record StockAdjustmentResponse(
    [property: Description("Ledger id of the movement.")] long MovementId,
    [property: Description("The position after the movement.")] StockRow Stock);

/// <summary>A counter sale (9e, #479): units of one part leave one hub, sold to a walk-in customer.</summary>
[Description("A counter sale: units of one part sold at one hub, with the POS receipt or invoice number.")]
public sealed record CounterSaleRequest(
    [property: Description("Hub id.")] short WarehouseId,
    [property: Description("Part id.")] long PartId,
    [property: Description("Units sold, greater than zero.")] decimal Quantity,
    [property: Description("The POS receipt or invoice number (the sale's source document).")] string DocumentRef);

public sealed class CounterSaleRequestValidator : AbstractValidator<CounterSaleRequest>
{
    public CounterSaleRequestValidator()
    {
        RuleFor(r => r.WarehouseId).GreaterThan((short)0).WithMessage("Choose a hub.");
        RuleFor(r => r.PartId).GreaterThan(0).WithMessage("Choose a part.");
        RuleFor(r => r.Quantity).GreaterThan(0).LessThan(InventoryLimits.MaxQuantity).PrecisionScale(12, 3, true).WithName("Units sold");
        RuleFor(r => r.DocumentRef).NotEmpty().WithMessage("Enter the POS receipt or invoice number.");
        RuleFor(r => r.DocumentRef).MaximumLength(InventoryLimits.MaxDocumentRefLength)
            .WithMessage($"The receipt or invoice number is at most {InventoryLimits.MaxDocumentRefLength} characters.");
    }
}

/// <summary>The recorded sale: its ledger movement and the position after it.</summary>
[Description("The recorded counter sale: its ledger movement and the stock position after it.")]
public sealed record CounterSaleResponse(
    [property: Description("Ledger id of the ISSUE_SALE movement.")] long MovementId,
    [property: Description("The position after the sale.")] StockRow Stock);

/// <summary>Limits shared by the Inventory requests (the column types of the database).</summary>
public static class InventoryLimits
{
    /// <summary>Exclusive bound of <c>numeric(12,3)</c>.</summary>
    public const decimal MaxQuantity = 1_000_000_000m;

    public const int MaxNoteLength = 300;

    /// <summary>The length of <c>stock_movement.external_doc_ref</c>.</summary>
    public const int MaxDocumentRefLength = 40;
}
