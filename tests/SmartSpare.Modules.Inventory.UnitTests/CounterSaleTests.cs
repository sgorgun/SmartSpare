using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Modules.Inventory.Domain.Stock;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory;

/// <summary>
/// The counter sale's rules that the API decides before the database (STAGE_9_PLAN 4, #479): who may sell where, which
/// position, which records, and what a request must carry. The database repeats them in <c>inventory.record_counter_sale</c>.
/// </summary>
public sealed class CounterSaleTests
{
    private static readonly ChosenReference Hub = new("warehouse", "KLP", IsArchived: false);
    private static readonly ChosenReference Part = new("part", "CP-4821", IsArchived: false);

    [Fact]
    public void A_keeper_sells_a_stocked_active_part_at_the_own_hub()
    {
        CounterSaleAdmission.Check(mayWriteHub: true, stocked: true, Hub, Part).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void Another_hub_is_refused_first_even_when_the_position_is_missing()
    {
        // The user hears the reason that applies to them (SS302) before what the position lacks.
        var result = CounterSaleAdmission.Check(mayWriteHub: false, stocked: false, default, default);

        result.Error.Code.ShouldBe("SS302");
    }

    [Fact]
    public void A_part_not_stocked_at_the_hub_is_not_found()
    {
        CounterSaleAdmission.Check(mayWriteHub: true, stocked: false, default, default).Error.Code
            .ShouldBe("Inventory.StockPositionNotFound");
    }

    [Theory]
    [InlineData(true, false, "warehouse", "KLP")]
    [InlineData(false, true, "part", "CP-4821")]
    [InlineData(true, true, "warehouse", "KLP")]   // the hub is named first
    public void An_archived_hub_or_part_is_refused_by_name(bool hubArchived, bool partArchived, string what, string code)
    {
        var result = CounterSaleAdmission.Check(
            mayWriteHub: true, stocked: true, Hub with { IsArchived = hubArchived }, Part with { IsArchived = partArchived });

        result.Error.Code.ShouldBe("SS500");
        result.Error.Description.ShouldContain(what);
        result.Error.Description.ShouldContain(code);
    }

    [Theory]
    [InlineData(1, "POS-1", true)]
    [InlineData(0.001, "POS-1", true)]
    [InlineData(0, "POS-1", false)]        // nothing sold
    [InlineData(-1, "POS-1", false)]       // a return is not a sale
    [InlineData(1.0001, "POS-1", false)]   // at most three decimals
    [InlineData(1, "", false)]             // the receipt is the sale's source document
    [InlineData(1, "   ", false)]
    public void The_request_needs_a_positive_quantity_and_the_receipt_number(double quantity, string document, bool valid)
    {
        var result = new CounterSaleRequestValidator().Validate(new CounterSaleRequest(3, 1042, (decimal)quantity, document));

        result.IsValid.ShouldBe(valid);
    }

    [Fact]
    public void A_receipt_number_longer_than_the_ledger_column_is_refused_with_its_limit()
    {
        var result = new CounterSaleRequestValidator().Validate(
            new CounterSaleRequest(3, 1042, 1, new string('9', InventoryLimits.MaxDocumentRefLength + 1)));

        result.Errors.ShouldHaveSingleItem().ErrorMessage.ShouldContain("40");
    }
}
