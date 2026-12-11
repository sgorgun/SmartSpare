using System.Globalization;
using SmartSpare.ApiContracts.Procurement;

namespace SmartSpare.Web.Client.Features.Procurement;

/// <summary>
/// A line in the order editor (PR 7r2). A new line comes from the part picker with the supplier's terms and today's price;
/// a line already on the draft keeps its fixed price (ADR 0030), and its terms are known only while the part is still
/// orderable. The server decides every rule (SS400–SS402, SS500); the editor only proposes the minimum and shows the terms.
/// </summary>
public sealed class OrderLineRow
{
    public required long PartId { get; init; }

    public required string Label { get; init; }

    public string? Description { get; init; }

    public decimal Quantity { get; set; }

    /// <summary>The price on the order (a kept line) or the price a new line gets today.</summary>
    public decimal? UnitPrice { get; init; }

    public decimal? Moq { get; init; }

    public decimal? PackSize { get; init; }

    public decimal? Amount => UnitPrice * Quantity;

    public static OrderLineRow From(OrderablePart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return new OrderLineRow
        {
            PartId = part.PartId,
            Label = $"{part.BrandCode} {part.OemPartNumber}",
            Description = part.Description,
            Quantity = part.Moq,
            UnitPrice = part.UnitPrice,
            Moq = part.Moq,
            PackSize = part.PackSize,
        };
    }

    /// <summary>A line of the draft as read, with the terms of the supplier's offer if the part is still orderable.</summary>
    public static OrderLineRow From(PurchaseOrderLineResponse line, OrderablePart? offer)
    {
        ArgumentNullException.ThrowIfNull(line);
        return new OrderLineRow
        {
            PartId = line.PartId,
            Label = $"{line.BrandCode} {line.OemPartNumber}".Trim(),
            Description = line.Description,
            Quantity = line.Quantity,
            UnitPrice = line.UnitPrice,
            Moq = offer?.Moq,
            PackSize = offer?.PackSize,
        };
    }

    /// <summary>"Minimum 20, packs of 20": the supplier's terms in words, or null when they are not known.</summary>
    public string? Terms(Func<string, object[], string> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return Moq is { } moq && PackSize is { } pack
            ? text("OrderEditor.Terms", [Number(moq), Number(pack)])
            : null;
    }

    public PurchaseOrderLineRequest ToRequest() => new(PartId, Quantity);

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.CurrentCulture);
}
