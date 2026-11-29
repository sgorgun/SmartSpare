using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Modules.Fleet.Domain.Customers;
using SmartSpare.Modules.Fleet.Features.Customers;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain;

/// <summary>Customers (STAGE_7_PLAN 3.5 and 14.5, PR 7l1b): the record's rules and how a masked name looks.</summary>
public sealed class CustomerTests
{
    private static readonly CustomerProfile Farm = new(CustomerKind.Company, 3, 1250.5m);

    [Fact]
    public void A_customer_is_created_with_a_normalised_code_and_a_trimmed_name()
    {
        var customer = Customer.Create(" cust-000007 ", "  Žalioji Lanka ŽŪB ", Farm).Value;

        customer.Code.ShouldBe("CUST-000007");
        customer.Name.ShouldBe("Žalioji Lanka ŽŪB");
        customer.Kind.ShouldBe(CustomerKind.Company);
        customer.RegionWarehouseId.ShouldBe((short)3);
        customer.FarmSizeHa.ShouldBe(1250.5m);
        customer.AnonymisedAt.ShouldBeNull();
    }

    [Theory]
    [InlineData("CUST-7")]
    [InlineData("C-000007")]
    [InlineData("CUST-0000071")]
    [InlineData(null)]
    public void The_code_is_CUST_and_six_digits(string? code) =>
        Customer.Create(code, "Farm", Farm).Error.ShouldBe(Customer.InvalidCode);

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void A_name_is_required(string? name) =>
        Customer.Create("CUST-000007", name, Farm).Error.ShouldBe(CatalogErrors.InvalidName);

    [Fact]
    public void The_name_has_at_most_200_characters() =>
        Customer.Create("CUST-000007", new string('a', 201), Farm).Error.ShouldBe(CatalogErrors.InvalidName);

    [Theory]
    [InlineData((short)0)]
    [InlineData((short)-1)]
    public void A_regional_hub_is_required(short hub) =>
        Customer.Create("CUST-000007", "Farm", Farm with { RegionWarehouseId = hub }).Error.ShouldBe(Customer.InvalidRegion);

    [Theory]
    [InlineData("0")]
    [InlineData("0.05")]
    [InlineData("10.25")]
    [InlineData("10000000")]
    public void The_farm_size_is_0_1_to_9999999_9_hectares_with_one_decimal(string size) =>
        Customer.Create("CUST-000007", "Farm", Farm with { FarmSizeHa = decimal.Parse(size, System.Globalization.CultureInfo.InvariantCulture) })
            .Error.ShouldBe(Customer.InvalidFarmSize);

    [Fact]
    public void The_farm_size_may_be_unknown() =>
        Customer.Create("CUST-000007", "Farm", Farm with { FarmSizeHa = null }).IsSuccess.ShouldBeTrue();

    [Fact]
    public void An_unknown_kind_is_refused() =>
        Customer.Create("CUST-000007", "Farm", Farm with { Kind = (CustomerKind)9 }).Error.ShouldBe(Customer.InvalidKind);

    [Theory]
    [InlineData("company", false)]
    [InlineData(" Individual ", true)]
    public void A_kind_is_read_from_its_name(string text, bool individual) =>
        Customer.ParseKind(text).Value.ShouldBe(individual ? CustomerKind.Individual : CustomerKind.Company);

    [Theory]
    [InlineData("farmer")]
    [InlineData(null)]
    public void Only_company_and_individual_are_kinds(string? text) => Customer.ParseKind(text).Error.ShouldBe(Customer.InvalidKind);

    [Fact]
    public void Update_reports_whether_anything_changed()
    {
        var customer = Customer.Create("CUST-000007", "Farm", Farm).Value;

        customer.Update("Farm", Farm).Value.ShouldBeFalse();
        customer.Update("Farm", Farm with { FarmSizeHa = 900m }).Value.ShouldBeTrue();
        customer.Update("Jonas Petraitis", Farm with { Kind = CustomerKind.Individual, FarmSizeHa = 900m }).Value.ShouldBeTrue();

        customer.Name.ShouldBe("Jonas Petraitis");
        customer.Kind.ShouldBe(CustomerKind.Individual);
    }

    [Fact]
    public void A_refused_update_changes_nothing()
    {
        var customer = Customer.Create("CUST-000007", "Farm", Farm).Value;

        customer.Update("Other", Farm with { RegionWarehouseId = 0 }).Error.ShouldBe(Customer.InvalidRegion);
        customer.Update("", Farm with { RegionWarehouseId = 5 }).Error.ShouldBe(CatalogErrors.InvalidName);

        customer.Name.ShouldBe("Farm");
        customer.RegionWarehouseId.ShouldBe((short)3);
    }

    [Fact]
    public void An_anonymised_customer_is_never_changed()
    {
        var customer = Customer.Create("CUST-000007", Customer.AnonymisedName, Farm).Value;
        typeof(Customer).GetProperty(nameof(Customer.AnonymisedAt))!.SetValue(customer, DateTimeOffset.UnixEpoch);

        customer.Update("Back again", Farm).Error.ShouldBe(Customer.Anonymised);
        customer.Name.ShouldBe(Customer.AnonymisedName);
    }

    /// <summary>The one masking rule (plan 14.7): a private farmer as code and initials, a company as it is.</summary>
    [Theory]
    [InlineData("Petras Kazlauskas", true, "CUST-000003 · P. K.")]
    [InlineData("  Ona   Butkus ", true, "CUST-000003 · O. B.")]
    [InlineData("Žalioji Lanka ŽŪB", false, "Žalioji Lanka ŽŪB")]
    public void A_private_farmer_is_masked_to_code_and_initials_and_a_company_is_not(string name, bool individual, string shown) =>
        CustomerName.Mask("CUST-000003", name, individual ? CustomerKind.Individual : CustomerKind.Company).ShouldBe(shown);

    [Fact]
    public void Masking_a_record_also_says_so()
    {
        var customer = new CustomerDto(7, "CUST-000007", "Jonas Petraitis", false, CustomerKinds.Individual, 3, null, null, false, "1");

        CustomerCatalog.Mask(customer).ShouldBe(customer with { Name = "CUST-000007 · J. P.", NameMasked = true });
        CustomerCatalog.Mask(customer with { Kind = CustomerKinds.Company }).ShouldBe(customer with { Kind = CustomerKinds.Company });
        CustomerCatalog.Definition.MaskLookup!(new CatalogLookupItem(7, "CUST-000007", "Jonas Petraitis", CustomerKinds.Individual)).Name.ShouldBe("CUST-000007 · J. P.");
        CustomerCatalog.Definition.MaskLookup!(new CatalogLookupItem(8, "CUST-000008", "Agro Vilnis ŽŪB", CustomerKinds.Company)).Name.ShouldBe("Agro Vilnis ŽŪB");
    }

    [Fact]
    public void The_catalogue_creates_and_changes_a_customer_from_the_api_write()
    {
        var write = new CustomerWrite("cust-000008", "Ona Butkus", CustomerKinds.Individual, 4, null);

        var created = CustomerCatalog.Definition.Create(write).Value;
        created.Kind.ShouldBe(CustomerKind.Individual);
        CustomerCatalog.Definition.Update(created, write with { Kind = CustomerKinds.Company }).Value.ShouldBeTrue();
        created.Kind.ShouldBe(CustomerKind.Company);

        CustomerCatalog.Definition.Create(write with { Kind = "farmer" }).Error.ShouldBe(Customer.InvalidKind);
        CustomerCatalog.Definition.Update(created, write with { Kind = "farmer" }).Error.ShouldBe(Customer.InvalidKind);
    }

    [Theory]
    [InlineData("CUST-000007", "Farm", "company", (short)3, null, true)]
    [InlineData("cust-000007", "Farm", "individual", (short)3, "0.1", true)]
    [InlineData("CUST-7", "Farm", "company", (short)3, null, false)]
    [InlineData("CUST-000007", "", "company", (short)3, null, false)]
    [InlineData("CUST-000007", "Farm", "farmer", (short)3, null, false)]
    [InlineData("CUST-000007", "Farm", "company", (short)0, null, false)]
    [InlineData("CUST-000007", "Farm", "company", (short)3, "0", false)]
    public void The_api_validator_checks_the_write(string code, string name, string kind, short hub, string? size, bool valid) =>
        new CustomerWriteValidator().Validate(new CustomerWrite(code, name, kind, hub,
            size is null ? null : decimal.Parse(size, System.Globalization.CultureInfo.InvariantCulture))).IsValid.ShouldBe(valid);
}
