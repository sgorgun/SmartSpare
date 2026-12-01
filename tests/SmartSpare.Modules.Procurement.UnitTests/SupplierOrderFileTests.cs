using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The supplier's file of an exported purchase order (#304, STAGE_7_PLAN 14.19 item 4): one row per line with the
/// supplier's part number, quantity, price, currency and expected date, in invariant formats; none before the export.
/// </summary>
public sealed class SupplierOrderFileTests
{
    private static SupplierOrderFile.Order Order(PoStatus status, DateOnly? expected = null) => new(
        "PO-2026-000412", "JD-PD", status, "EUR", expected ?? new DateOnly(2026, 12, 14),
        [
            new SupplierOrderFile.Line("JD-RE504836", "RE504836", "Engine oil filter", 40m, 46m, 1840m),
            new SupplierOrderFile.Line(null, "AL156625", "Air filter, outer", 2.5m, 118.4m, 296m),
        ]);

    [Fact]
    public void An_exported_order_gives_one_row_per_line_with_the_suppliers_number_price_currency_and_date()
    {
        var rows = SupplierOrderFile.Rows(Order(PoStatus.Exported)).Value;

        SupplierOrderFile.Columns.ShouldBe(["order_number", "supplier_code", "supplier_part_number", "oem_part_number", "description",
            "quantity", "unit_price", "currency", "line_amount", "expected_date"]);
        rows.Count.ShouldBe(2);
        rows[0].ShouldBe(["PO-2026-000412", "JD-PD", "JD-RE504836", "RE504836", "Engine oil filter", "40", "46.00", "EUR", "1840.00", "2026-12-14"]);
    }

    [Fact]
    public void A_line_without_a_supplier_number_carries_the_oem_number_and_quantities_keep_their_decimals()
    {
        var row = SupplierOrderFile.Rows(Order(PoStatus.Exported)).Value[1];

        row[2].ShouldBe("AL156625");
        (row[5], row[6], row[8]).ShouldBe(("2.5", "118.40", "296.00"));
    }

    [Theory]
    [InlineData(nameof(PoStatus.Exported))]
    [InlineData(nameof(PoStatus.PartiallyReceived))]
    [InlineData(nameof(PoStatus.Received))]
    public void The_file_stays_available_while_the_goods_are_received(string status) =>
        SupplierOrderFile.Rows(Order(Enum.Parse<PoStatus>(status))).IsSuccess.ShouldBeTrue();

    [Theory]
    [InlineData(nameof(PoStatus.Draft), "draft")]
    [InlineData(nameof(PoStatus.PendingApproval), "pending approval")]
    [InlineData(nameof(PoStatus.Approved), "approved")]
    [InlineData(nameof(PoStatus.Cancelled), "cancelled")]
    public void An_order_that_was_never_sent_has_no_file(string status, string words)
    {
        var refused = SupplierOrderFile.Rows(Order(Enum.Parse<PoStatus>(status)));

        refused.IsFailure.ShouldBeTrue();
        refused.Error.Code.ShouldBe("Procurement.NotExported");
        refused.Error.Description.ShouldContain(words);
    }

    [Fact]
    public void An_order_without_an_expected_date_leaves_the_column_empty_and_the_file_is_named_after_the_order()
    {
        var order = Order(PoStatus.Exported) with { ExpectedDate = null };

        SupplierOrderFile.Rows(order).Value.ShouldAllBe(r => r[9] == null);
        SupplierOrderFile.FileName("PO-2026-000412").ShouldBe("PO-2026-000412.csv");
    }
}
