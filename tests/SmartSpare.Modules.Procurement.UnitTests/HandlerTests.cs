using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Features.PartSuppliers;
using SmartSpare.Modules.Procurement.Features.SupplierContacts;
using SmartSpare.Modules.Procurement.Features.SupplierPrices;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Queries;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement;

/// <summary>The command rules of Procurement that need no database: validation and the version a write must send.</summary>
public sealed class HandlerTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Command_validators_apply_the_request_rules()
    {
        new OfferPartCommandValidator().TestValidate(new OfferPartCommand(1, new SupplierPartCreate(5, null, 10, 5, 28, false))).IsValid.ShouldBeTrue();
        new OfferPartCommandValidator().TestValidate(new OfferPartCommand(1, new SupplierPartCreate(0, null, 12, 5, 0, false))).Errors.Count.ShouldBe(3);
        new ChangeSupplierPartCommandValidator().TestValidate(new ChangeSupplierPartCommand(1, new SupplierPartChange(null, 10, 5, 28), 1)).IsValid.ShouldBeTrue();
        new ChangeSupplierPartCommandValidator().TestValidate(new ChangeSupplierPartCommand(1, new SupplierPartChange(new string('x', 41), 10, 3, 28), 1))
            .Errors.Count.ShouldBe(2);
        new AddPriceCommandValidator().TestValidate(new AddPriceCommand(1, new SupplierPriceCreate(new DateOnly(2027, 1, 1), 18.4m, "EUR"))).IsValid.ShouldBeTrue();
        new AddPriceCommandValidator().TestValidate(new AddPriceCommand(1, new SupplierPriceCreate(new DateOnly(2027, 1, 1), 0.001m, "EURO"))).Errors.Count.ShouldBe(2);
        new AddSupplierContactCommandValidator().TestValidate(new AddSupplierContactCommand(1, new SupplierContactWrite("Anna", null, "anna@x.example", null, null)))
            .IsValid.ShouldBeTrue();
        new ChangeSupplierContactCommandValidator().TestValidate(new ChangeSupplierContactCommand(1, 2, new SupplierContactWrite("", null, "no", "call me", null), 1))
            .Errors.Count.ShouldBe(3);
    }

    [Fact]
    public async Task Changing_a_part_supplier_without_the_version_read_is_refused_before_the_database()
    {
        await using var db = OfflineContext();
        var handler = new PartSupplierHandler(db, new EfUnitOfWork<ProcurementDbContext>(db), new SupplierPartFunctions(db), new NoUser(), TimeProvider.System);

        (await handler.Handle(new ChangeSupplierPartCommand(1, new SupplierPartChange(null, 10, 5, 28), null), Ct)).Error.ShouldBe(CatalogErrors.VersionRequired);
        (await handler.Handle(new SupplierPartActionCommand(1, SupplierPartAction.MakePrimary, null), Ct)).Error.ShouldBe(CatalogErrors.VersionRequired);
    }

    [Fact]
    public async Task Changing_a_contact_without_the_version_read_is_refused_before_the_database()
    {
        await using var db = OfflineContext();
        var handler = new SupplierContactHandler(db, new EfUnitOfWork<ProcurementDbContext>(db), new SupplierContactFunctions(db));

        var result = await handler.Handle(new ChangeSupplierContactCommand(1, 2, new SupplierContactWrite("Anna", null, null, null, null), null), Ct);

        result.Error.ShouldBe(CatalogErrors.VersionRequired);
    }

    /// <summary>A context that is never connected: the tested paths return before the first query.</summary>
    private static ProcurementDbContext OfflineContext() =>
        new(new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql("Host=offline.invalid;Database=none").Options);

    private sealed class NoUser : ICurrentUser
    {
        public Guid? UserId => null;

        public string? Reason => null;

        public IReadOnlyCollection<string> Roles => [];

        public IReadOnlyCollection<short> WarehouseIds => [];
    }
}
