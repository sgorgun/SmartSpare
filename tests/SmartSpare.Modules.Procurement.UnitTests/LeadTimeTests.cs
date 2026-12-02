using FluentValidation.TestHelper;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Procurement;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Contracts;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Features.LeadTimes;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement;

/// <summary>The default lead time and what Procurement tells Forecasting about lead times (ADR 0030 decision 4, PR 7k3c2).</summary>
public sealed class LeadTimeTests
{
    [Fact]
    public void The_default_lead_time_is_1_to_365_days_and_a_change_is_reported()
    {
        var policy = (LeadTimePolicy)Activator.CreateInstance(typeof(LeadTimePolicy), nonPublic: true)!;

        policy.Change(30).Value.ShouldBeTrue();
        policy.Change(30).Value.ShouldBeFalse();
        policy.Change(0).Error.ShouldBe(LeadTimePolicy.InvalidDefault);
        policy.Change(366).Error.ShouldBe(LeadTimePolicy.InvalidDefault);
        policy.DefaultLeadTimeDays.ShouldBe((short)30);
        policy.Id.ShouldBe(LeadTimePolicy.SingletonId);
    }

    [Fact]
    public void Only_an_active_primary_part_supplier_gives_the_part_its_supplier_and_lead_time()
    {
        var offer = Offer(1, 11, 28);
        LeadTimePolicy.PrimaryOf(offer).ShouldBe(((int?)null, (short?)null));
        LeadTimePolicy.PrimaryOf(null).ShouldBe(((int?)null, (short?)null));

        offer.MakePrimary();
        LeadTimePolicy.PrimaryOf(offer).ShouldBe(((int?)1, (short?)28));

        offer.Archive(DateTimeOffset.UnixEpoch, null);
        LeadTimePolicy.PrimaryOf(offer).ShouldBe(((int?)null, (short?)null));
    }

    [Fact]
    public void Snapshots_name_every_part_once_with_its_primary_or_none()
    {
        var primary = Offer(1, 11, 28);
        primary.MakePrimary();
        var other = Offer(2, 11, 14);
        var lonely = Offer(3, 22, 7);

        var snapshots = LeadTimePublication.Snapshots([22, 11, 11], [primary, other, lonely], [], Today);

        snapshots.ShouldBe([new PrimarySupplierSnapshot(11, 1, 28, 1, 1), new PrimarySupplierSnapshot(22, null, null)]);
    }

    [Fact]
    public void A_snapshot_carries_the_primary_s_order_terms_and_the_price_in_effect_today()
    {
        var primary = WithId(Offer(1, 11, 28), 501);
        primary.MakePrimary();
        var other = WithId(Offer(2, 11, 14), 502);
        SupplierPrice[] prices =
        [
            Price(501, Today.AddDays(-30), 18.50m), Price(501, Today, 19.10m), Price(501, Today.AddDays(1), 25.00m), Price(502, Today, 1.00m),
        ];

        LeadTimePublication.Snapshots([11], [primary, other], prices, Today)
            .ShouldBe([new PrimarySupplierSnapshot(11, 1, 28, 1, 1, 19.10m, "EUR")], "the newest price that has started; tomorrow's waits for the daily job");
        LeadTimePublication.Snapshots([11], [primary], [Price(501, Today.AddDays(1), 25.00m)], Today)
            .ShouldBe([new PrimarySupplierSnapshot(11, 1, 28, 1, 1)], "no price in effect yet");
        LeadTimePublication.InEffect(501, prices, Today.AddDays(1))!.UnitPrice.ShouldBe(25.00m);
    }

    [Fact]
    public void A_change_matters_to_forecasting_when_the_part_supplier_was_or_is_primary()
    {
        var offer = Offer(1, 11, 28);
        LeadTimePublication.Matters(wasPrimary: false, offer).ShouldBeFalse();
        LeadTimePublication.Matters(wasPrimary: true, offer).ShouldBeTrue();
        offer.MakePrimary();
        LeadTimePublication.Matters(wasPrimary: false, offer).ShouldBeTrue();
        LeadTimePublication.After(offer, [], Today).ShouldBe(new PrimarySupplierSnapshot(11, 1, 28, 1, 1));
        offer.Archive(DateTimeOffset.UnixEpoch, null);
        LeadTimePublication.After(offer, [], Today).ShouldBe(new PrimarySupplierSnapshot(11, null, null), "an archived primary leaves the part without terms");
    }

    [Fact]
    public void An_empty_snapshot_list_queues_no_event()
    {
        var events = new RecordingUnitOfWork();

        LeadTimePublication.QueuePrimaries(events, []);
        LeadTimePublication.QueuePrimaries(events, [new PrimarySupplierSnapshot(11, null, null)]);

        events.Events.ShouldHaveSingleItem().ShouldBeOfType<PrimarySupplierChanged>();
    }

    [Fact]
    public void The_policy_validators_and_the_version_guard_hold()
    {
        new ChangeLeadTimePolicyCommandValidator().TestValidate(new ChangeLeadTimePolicyCommand(new LeadTimePolicyWrite(21), 1)).IsValid.ShouldBeTrue();
        new ChangeLeadTimePolicyCommandValidator().TestValidate(new ChangeLeadTimePolicyCommand(new LeadTimePolicyWrite(0), 1)).IsValid.ShouldBeFalse();
    }

    [Fact]
    public async Task Changing_the_policy_without_the_version_read_is_refused_before_the_database()
    {
        await using var db = new ProcurementDbContext(new DbContextOptionsBuilder<ProcurementDbContext>().UseNpgsql("Host=offline.invalid;Database=none").Options);
        var handler = new LeadTimePolicyHandler(db, new EfUnitOfWork<ProcurementDbContext>(db));

        var result = await handler.Handle(new ChangeLeadTimePolicyCommand(new LeadTimePolicyWrite(21), null), TestContext.Current.CancellationToken);

        result.Error.ShouldBe(CatalogErrors.VersionRequired);
    }

    private static readonly DateOnly Today = new(2026, 12, 2);

    private static SupplierPart WithId(SupplierPart offer, long id)
    {
        typeof(SupplierPart).GetProperty(nameof(SupplierPart.Id))!.SetValue(offer, id);
        return offer;
    }

    private static SupplierPrice Price(long supplierPartId, DateOnly validFrom, decimal unitPrice) =>
        new() { SupplierPartId = supplierPartId, ValidFrom = validFrom, UnitPrice = unitPrice, CurrencyCode = "EUR" };

    private static SupplierPart Offer(int supplierId, long partId, short leadTime) =>
        SupplierPart.Create(supplierId, partId, new SupplyTerms(null, 1, 1, leadTime)).Value;

    private sealed class RecordingUnitOfWork : IUnitOfWork
    {
        public List<SmartSpare.SharedKernel.IIntegrationEvent> Events { get; } = [];

        public void AddIntegrationEvent(SmartSpare.SharedKernel.IIntegrationEvent integrationEvent) => Events.Add(integrationEvent);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
