using SmartSpare.Modules.Procurement.Domain.Suppliers;

namespace SmartSpare.Modules.Procurement;

/// <summary>The supplier aggregate and its contact persons (PR 7k2, ADR 0030 decisions 5 to 7).</summary>
public sealed class SupplierTests
{
    private static readonly SupplierTerms Terms = new("de", " orders@claas-parts.example ", 28, "eur");

    [Fact]
    public void A_supplier_is_created_with_normalised_code_country_mailbox_and_currency()
    {
        var supplier = Supplier.Create(" claas-pl ", " CLAAS Parts Logistics ", Terms).Value;

        (supplier.Code, supplier.Name, supplier.CountryCode, supplier.OrderEmail, supplier.CurrencyCode)
            .ShouldBe(("CLAAS-PL", "CLAAS Parts Logistics", "DE", "orders@claas-parts.example", "EUR"));
        supplier.DefaultLeadTimeDays.ShouldBe((short)28);
        supplier.IsArchived.ShouldBeFalse();
    }

    [Theory]
    [InlineData("C", "Procurement.InvalidSupplierCode")]
    [InlineData("CLAAS_PL", "Procurement.InvalidSupplierCode")]
    [InlineData("A-CODE-LONGER-THAN-20", "Procurement.InvalidSupplierCode")]
    public void An_invalid_code_is_refused(string code, string error) =>
        Supplier.Create(code, "Name", Terms).Error.Code.ShouldBe(error);

    [Theory]
    [InlineData("DEU", null, (short)28, "EUR", "Procurement.InvalidSupplierCountry")]
    [InlineData("DE", "not-an-address", (short)28, "EUR", "Procurement.InvalidOrderEmail")]
    [InlineData("DE", null, (short)0, "EUR", "Procurement.InvalidLeadTime")]
    [InlineData("DE", null, (short)366, "EUR", "Procurement.InvalidLeadTime")]
    [InlineData("DE", null, (short)28, "EURO", "Procurement.InvalidCurrency")]
    public void Invalid_terms_are_refused(string country, string? email, short leadTime, string currency, string error) =>
        Supplier.Create("CLAAS-PL", "Name", new SupplierTerms(country, email, leadTime, currency)).Error.Code.ShouldBe(error);

    [Fact]
    public void An_empty_mailbox_is_stored_as_none()
    {
        Supplier.Create("CLAAS-PL", "Name", Terms with { OrderEmail = "  " }).Value.OrderEmail.ShouldBeNull();
    }

    [Fact]
    public void An_update_reports_whether_anything_changed_and_keeps_the_code()
    {
        var supplier = Supplier.Create("CLAAS-PL", "CLAAS Parts Logistics", Terms).Value;

        supplier.Update("CLAAS Parts Logistics", Terms).Value.ShouldBeFalse();
        supplier.Update("CLAAS Parts Logistics", Terms with { DefaultLeadTimeDays = 21 }).Value.ShouldBeTrue();
        supplier.Update("CLAAS Parts", Terms with { DefaultLeadTimeDays = 21 }).Value.ShouldBeTrue();

        (supplier.Code, supplier.Name, supplier.DefaultLeadTimeDays).ShouldBe(("CLAAS-PL", "CLAAS Parts", (short)21));
    }

    [Fact]
    public void An_invalid_update_changes_nothing()
    {
        var supplier = Supplier.Create("CLAAS-PL", "CLAAS Parts Logistics", Terms).Value;

        supplier.Update("Other", Terms with { CurrencyCode = "E" }).Error.ShouldBe(Supplier.InvalidCurrency);
        supplier.Update(" ", Terms).IsFailure.ShouldBeTrue();

        (supplier.Name, supplier.CurrencyCode).ShouldBe(("CLAAS Parts Logistics", "EUR"));
    }

    [Fact]
    public void A_contact_is_created_with_trimmed_details_and_blank_fields_as_none()
    {
        var contact = SupplierContact.Create(7, new ContactDetails(" Anna Muster ", " ", " anna@supplier.example ", "+49 (5247) 12-0", "")).Value;

        (contact.SupplierId, contact.FullName, contact.JobTitle, contact.Email, contact.Phone, contact.Note)
            .ShouldBe((7, "Anna Muster", (string?)null, "anna@supplier.example", "+49 (5247) 12-0", (string?)null));
        contact.AnonymisedAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("", null, null, "Procurement.InvalidContactName")]
    [InlineData("Anna", "anna-at-supplier", null, "Procurement.InvalidContactEmail")]
    [InlineData("Anna", null, "call me", "Procurement.InvalidContactPhone")]
    public void Invalid_contact_details_are_refused(string name, string? email, string? phone, string error) =>
        SupplierContact.Create(1, new ContactDetails(name, null, email, phone, null)).Error.Code.ShouldBe(error);

    [Fact]
    public void A_long_job_title_and_note_are_cut_to_the_column_length()
    {
        var contact = SupplierContact.Create(1, new ContactDetails("Anna", new string('t', 120), null, null, new string('n', 600))).Value;

        (contact.JobTitle!.Length, contact.Note!.Length).ShouldBe((100, 500));
    }

    [Fact]
    public void A_contact_change_reports_whether_anything_changed()
    {
        var details = new ContactDetails("Anna Muster", "Buyer", null, null, null);
        var contact = SupplierContact.Create(1, details).Value;

        contact.Change(details).Value.ShouldBeFalse();
        contact.Change(details with { JobTitle = "Key account manager" }).Value.ShouldBeTrue();
        contact.JobTitle.ShouldBe("Key account manager");
        contact.Change(details with { FullName = "" }).Error.ShouldBe(SupplierContact.InvalidName);
    }

    [Fact]
    public void An_anonymised_contact_is_never_changed_again()
    {
        var contact = SupplierContact.Create(1, new ContactDetails("Anna Muster", null, null, null, null)).Value;
        typeof(SupplierContact).GetProperty(nameof(SupplierContact.AnonymisedAt))!.SetValue(contact, DateTimeOffset.UnixEpoch);

        contact.Change(new ContactDetails("Anna Muster", "Buyer", null, null, null)).Error.ShouldBe(SupplierContact.Anonymised);
    }

    [Fact]
    public void An_empty_name_is_refused_when_a_supplier_is_created() =>
        Supplier.Create("CLAAS-PL", " ", Terms).Error.Code.ShouldBe("Catalog.InvalidName");
}
