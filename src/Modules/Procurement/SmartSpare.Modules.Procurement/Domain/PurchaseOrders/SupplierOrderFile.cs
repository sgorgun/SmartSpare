using System.Globalization;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

/// <summary>
/// The file sent to the supplier for an exported purchase order (#304, STAGE_7_PLAN 5.1 and 14.19 item 4): one row per line
/// with the supplier's part number, quantity, price, currency and the expected date. Only the order's own data goes into
/// it: no contact person or other personal data. The export step produces it, so it exists once the order is exported and
/// stays available while the goods are being received.
/// </summary>
internal static class SupplierOrderFile
{
    public static readonly IReadOnlyList<string> Columns =
    [
        "order_number", "supplier_code", "supplier_part_number", "oem_part_number", "description",
        "quantity", "unit_price", "currency", "line_amount", "expected_date",
    ];

    /// <summary>A line of the order; the supplier part number is the OEM number when the supplier has none of its own.</summary>
    public sealed record Line(string? SupplierPartNumber, string OemPartNumber, string Description, decimal Quantity, decimal UnitPrice, decimal LineAmount);

    /// <summary>The order the file is built from.</summary>
    public sealed record Order(string Number, string SupplierCode, PoStatus Status, string CurrencyCode, DateOnly? ExpectedDate, IReadOnlyList<Line> Lines);

    /// <summary>Refused for an order that was never exported: it has not been sent to the supplier.</summary>
    public static Error NotExported(PoStatus status) => Error.Conflict(
        "Procurement.NotExported", $"A purchase order that is {OrderErrors.StatusText(status)} has no supplier file; export it first.");

    /// <summary>Whether the order has a supplier file: exported, partially received or received.</summary>
    public static bool HasFile(PoStatus status) => status is PoStatus.Exported or PoStatus.PartiallyReceived or PoStatus.Received;

    /// <summary>The rows of the file, in line order, or the refusal for an order without a file.</summary>
    public static Result<IReadOnlyList<IReadOnlyList<string?>>> Rows(Order order)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (!HasFile(order.Status))
        {
            return NotExported(order.Status);
        }

        var expected = order.ExpectedDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        IReadOnlyList<IReadOnlyList<string?>> rows =
        [
            .. order.Lines.Select(l => (IReadOnlyList<string?>)
            [
                order.Number, order.SupplierCode, string.IsNullOrWhiteSpace(l.SupplierPartNumber) ? l.OemPartNumber : l.SupplierPartNumber,
                l.OemPartNumber, l.Description, QuantityText(l.Quantity), MoneyText(l.UnitPrice), order.CurrencyCode, MoneyText(l.LineAmount), expected,
            ]),
        ];
        return Result.Success(rows);
    }

    /// <summary>The file name: the order number, so each order keeps its own file.</summary>
    public static string FileName(string orderNumber) => $"{orderNumber}.csv";

    private static string QuantityText(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    private static string MoneyText(decimal value) => value.ToString("0.00", CultureInfo.InvariantCulture);
}
