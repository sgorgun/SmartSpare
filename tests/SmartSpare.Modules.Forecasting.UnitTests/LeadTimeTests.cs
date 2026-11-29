using SmartSpare.Modules.Forecasting.Domain.LeadTimes;

namespace SmartSpare.Modules.Forecasting;

/// <summary>A part's lead time for forecasting: the primary supplier's, else the default (ADR 0030 decision 4, PR 7k3c2).</summary>
public sealed class LeadTimeTests
{
    [Fact]
    public void The_primary_suppliers_lead_time_wins_over_the_default() =>
        LeadTimeResolution.Resolve(14, 30).ShouldBe(new LeadTime(14, LeadTimeSource.PrimarySupplier));

    [Fact]
    public void Without_a_primary_supplier_the_default_applies() =>
        LeadTimeResolution.Resolve(null, 30).ShouldBe(new LeadTime(30, LeadTimeSource.Default));

    [Fact]
    public void Without_either_copy_there_is_no_lead_time_yet() =>
        LeadTimeResolution.Resolve(null, null).ShouldBeNull();

    [Theory]
    [InlineData((short)0)]
    [InlineData((short)-1)]
    public void A_non_positive_lead_time_never_counts(short days)
    {
        LeadTimeResolution.Resolve(days, 30)!.Source.ShouldBe(LeadTimeSource.Default);
        LeadTimeResolution.Resolve(null, days).ShouldBeNull();
    }
}
