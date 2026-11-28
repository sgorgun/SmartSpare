using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement;

/// <summary>Part suppliers and new prices (PR 7k3a, ADR 0030 decisions 1 and 3).</summary>
public sealed class SupplierPartTests
{
    private static readonly SupplyTerms Terms = new(" CPL-1 ", 10m, 5m, 28);

    private static readonly DateOnly Today = new(2026, 12, 1);

    [Fact]
    public void A_part_supplier_is_created_with_trimmed_number_and_not_primary()
    {
        var sp = SupplierPart.Create(1, 1201, Terms).Value;

        (sp.SupplierId, sp.PartId, sp.SupplierPartNumber, sp.Moq, sp.PackSize, sp.LeadTimeDays, sp.IsPrimary, sp.IsArchived)
            .ShouldBe((1, 1201L, "CPL-1", 10m, 5m, (short)28, false, false));
    }

    [Theory]
    [InlineData(0, 5, 28, "Procurement.InvalidQuantities")]
    [InlineData(10, 0, 28, "Procurement.InvalidQuantities")]
    [InlineData(12, 5, 28, "Procurement.InvalidQuantities")]
    [InlineData(10.0001, 5, 28, "Procurement.InvalidQuantities")]
    [InlineData(10, 5, 0, "Procurement.InvalidLeadTime")]
    [InlineData(10, 5, 366, "Procurement.InvalidLeadTime")]
    public void Invalid_conditions_are_refused(double moq, double pack, int leadTime, string error) =>
        SupplierPart.Create(1, 1, new SupplyTerms(null, (decimal)moq, (decimal)pack, (short)leadTime)).Error.Code.ShouldBe(error);

    [Fact]
    public void A_long_supplier_part_number_is_refused() =>
        SupplierPart.Create(1, 1, Terms with { SupplierPartNumber = new string('X', 41) }).Error.ShouldBe(SupplierPart.InvalidPartNumber);

    [Fact]
    public void A_change_reports_whether_anything_changed()
    {
        var sp = SupplierPart.Create(1, 1, Terms).Value;

        sp.Change(Terms).Value.ShouldBeFalse();
        sp.Change(Terms with { LeadTimeDays = 21 }).Value.ShouldBeTrue();
        sp.LeadTimeDays.ShouldBe((short)21);
        sp.Change(Terms with { Moq = 7 }).IsFailure.ShouldBeTrue();
        sp.Moq.ShouldBe(10m);
    }

    [Fact]
    public void Archiving_a_primary_part_supplier_demotes_it_and_an_archived_one_never_becomes_primary()
    {
        var sp = SupplierPart.Create(1, 1, Terms).Value;
        sp.MakePrimary().Value.ShouldBeTrue();
        sp.MakePrimary().Value.ShouldBeFalse();

        sp.Archive(DateTimeOffset.UnixEpoch, Guid.Empty).ShouldBeTrue();
        sp.Archive(DateTimeOffset.UnixEpoch, Guid.Empty).ShouldBeFalse();

        (sp.IsArchived, sp.IsPrimary, sp.ArchivedAt).ShouldBe((true, false, (DateTimeOffset?)DateTimeOffset.UnixEpoch));
        sp.MakePrimary().Error.ShouldBe(SupplierPart.ArchivedNeverPrimary);
        sp.Restore().ShouldBeTrue();
        sp.Restore().ShouldBeFalse();
        (sp.IsArchived, sp.IsPrimary, sp.ArchivedAt).ShouldBe((false, false, (DateTimeOffset?)null));
    }

    [Fact]
    public void A_new_price_starts_today_or_later_and_defaults_to_the_supplier_currency()
    {
        NewPrice.Create(Today, Today, 18.40m, null, "EUR").Value.ShouldBe(new NewPrice(Today, 18.40m, "EUR"));
        NewPrice.Create(Today.AddDays(30), Today, 19m, " pln ", "EUR").Value.CurrencyCode.ShouldBe("PLN");
        NewPrice.Create(Today.AddDays(-1), Today, 18m, null, "EUR").Error.ShouldBe(NewPrice.StartsInThePast);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(1.001)]
    public void An_invalid_unit_price_is_refused(double price) =>
        NewPrice.Create(Today, Today, (decimal)price, null, "EUR").Error.ShouldBe(NewPrice.InvalidPrice);

    [Fact]
    public void An_invalid_currency_is_refused() =>
        NewPrice.Create(Today, Today, 1m, "EURO", "EUR").Error.ShouldBe(NewPrice.InvalidCurrency);

    [Fact]
    public void A_price_is_past_current_or_future()
    {
        var currentStart = new DateOnly(2026, 11, 1);

        NewPrice.StateOf(new DateOnly(2027, 1, 1), Today, currentStart).ShouldBe("future");
        NewPrice.StateOf(currentStart, Today, currentStart).ShouldBe("current");
        NewPrice.StateOf(new DateOnly(2026, 6, 1), Today, currentStart).ShouldBe("past");
    }
}
