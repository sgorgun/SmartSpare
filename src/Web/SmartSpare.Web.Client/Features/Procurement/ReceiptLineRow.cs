using System.Globalization;
using SmartSpare.ApiContracts.Procurement;

namespace SmartSpare.Web.Client.Features.Procurement;

/// <summary>
/// A receivable purchase-order line on the keeper's screen (PR 7r3): the quantity starts at the open quantity, which is
/// also its maximum (STAGE_7_PLAN 14.15 item 2: no over-receipt, no tolerance). Zero leaves the line out of the receipt.
/// </summary>
public sealed class ReceiptLineRow(ReceivableOrderLine line)
{
    public ReceivableOrderLine Line { get; } = line ?? throw new ArgumentNullException(nameof(line));

    public decimal Quantity { get; set; } = line.OpenQty;
}

/// <summary>
/// The receipt the screen sends (PR 7r3), checked the way the server checks it before anything is sent: at least one
/// line, each above zero with at most three decimals and never above its open quantity. The server repeats every rule
/// (SS403 for an over-receipt, SS302 for another hub) and its sentence is shown if it refuses anyway.
/// </summary>
public static class ReceiptLines
{
    /// <summary>The request, or the sentences of what is wrong (keys of the shared resources with their arguments).</summary>
    public static (PostGoodsReceiptRequest? Request, IReadOnlyList<(string Key, object[] Args)> Problems) Build(
        int supplierId, short warehouseId, string? deliveryNote, IEnumerable<ReceiptLineRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var problems = new List<(string, object[])>();
        var lines = new List<GoodsReceiptLineRequest>();
        foreach (var row in rows)
        {
            if (row.Quantity == 0)
            {
                continue;
            }

            var label = $"{row.Line.OrderNumber} {row.Line.OemPartNumber}";
            if (row.Quantity < 0 || decimal.Round(row.Quantity, 3) != row.Quantity)
            {
                problems.Add(("Receipt.QuantityInvalid", [label]));
            }
            else if (row.Quantity > row.Line.OpenQty)
            {
                problems.Add(("Receipt.OverReceipt", [label, Number(row.Line.OpenQty)]));
            }
            else
            {
                lines.Add(new GoodsReceiptLineRequest(row.Line.PurchaseOrderLineId, row.Quantity));
            }
        }

        if (problems.Count == 0 && lines.Count == 0)
        {
            problems.Add(("Receipt.NoLines", []));
        }

        var note = string.IsNullOrWhiteSpace(deliveryNote) ? null : deliveryNote.Trim();
        return problems.Count > 0 ? (null, problems) : (new PostGoodsReceiptRequest(supplierId, warehouseId, note, lines), problems);
    }

    /// <summary>The hubs to offer, the user's own first (a keeper receives only there; others keep the catalogue order).</summary>
    public static IReadOnlyList<T> OwnFirst<T>(IEnumerable<T> hubs, Func<T, long> id, IReadOnlyCollection<short> own)
    {
        ArgumentNullException.ThrowIfNull(hubs);
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(own);
        return [.. hubs.OrderBy(h => own.Contains((short)id(h)) ? 0 : 1)];
    }

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.CurrentCulture);
}
