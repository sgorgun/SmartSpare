using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.Caching;
using SmartSpare.Modules.Reporting.Infrastructure.Queries;

namespace SmartSpare.Modules.Reporting.UnitTests;

/// <summary>The KPI figures survive the read cache (ADR 0036): HybridCache keeps L1 entries serialised, so the rows' type must round-trip.</summary>
public sealed class KpiCacheTests
{
    [Fact]
    public async Task The_kpi_rows_are_cached_and_read_back_unchanged()
    {
        await using var services = new ServiceCollection().AddReadCache(new ConfigurationBuilder().Build()).BuildServiceProvider();
        var cache = services.GetRequiredService<ReadCache>();
        var loads = 0;
        List<KpiDashboardQueryHandler.KpiRow> rows = [new("KPI-03", 2.9m, DateTimeOffset.UnixEpoch, 140, "[{\"label\":\"x\"}]", 318, true)];

        var first = await cache.GetOrCreateAsync("test.kpis", "test:kpis", _ => { loads++; return ValueTask.FromResult(rows); }, TimeSpan.FromMinutes(1), [], TestContext.Current.CancellationToken);
        var second = await cache.GetOrCreateAsync("test.kpis", "test:kpis", _ => { loads++; return ValueTask.FromResult(rows); }, TimeSpan.FromMinutes(1), [], TestContext.Current.CancellationToken);

        loads.ShouldBe(1, "the second read is served from the cache");
        second.ShouldBe(rows);
        first.ShouldBe(rows);
    }
}
