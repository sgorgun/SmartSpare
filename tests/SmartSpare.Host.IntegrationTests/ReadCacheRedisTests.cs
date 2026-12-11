using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.Infrastructure.Caching;
using Testcontainers.Redis;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The read cache with Redis as L2 (ADR 0036), as the AppHost runs it locally: hosts (service providers, as replicas of
/// one service) share a Redis container. What one host loaded, another reads from L2 without loading; a tag removed on one
/// host is honoured by every read that reaches L2, while another host's own L1 copy lives until its local expiration
/// (HybridCache has no backplane), the bound ADR 0036 states.
/// </summary>
[Trait("Category", "Integration")]
public sealed class ReadCacheRedisTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:7.4").Build();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync() => await _redis.StartAsync(Ct);

    public async ValueTask DisposeAsync() => await _redis.DisposeAsync();

    [Fact]
    public async Task A_second_host_reads_the_first_hosts_entry_from_L2_and_L2_honours_its_invalidation()
    {
        await using var first = Host();
        await using var second = Host();
        var key = "test:" + Guid.NewGuid().ToString("N");
        var loads = 0;

        (await ReadAsync(first, key, () => { loads++; return 1; })).ShouldBe(1);
        var written = await InRedisAsync(first, key, previous: null);   // HybridCache writes L2 in the background
        (await ReadAsync(second, key, () => { loads++; return 2; })).ShouldBe(1, "the second host found the entry in Redis");
        loads.ShouldBe(1);

        await first.GetRequiredService<ReadCache>().InvalidateAsync("redis-test", Ct);

        (await ReadAsync(first, key, () => { loads++; return 3; })).ShouldBe(3, "the host that removed the tag loads again");
        await InRedisAsync(first, key, previous: written);
        (await ReadAsync(second, key, () => { loads++; return 4; })).ShouldBe(1, "the second host's L1 copy lives until its local expiration");
        await using var third = Host();
        (await ReadAsync(third, key, () => { loads++; return 5; })).ShouldBe(3, "a host without an L1 copy reads the reloaded entry from Redis");
        loads.ShouldBe(2);
    }

    /// <summary>
    /// Waits until Redis holds the entry of <paramref name="key"/> and it differs from <paramref name="previous"/>:
    /// HybridCache writes L2 after it answers the caller, so another host may read before the write lands.
    /// </summary>
    private static async Task<byte[]> InRedisAsync(ServiceProvider host, string key, byte[]? previous)
    {
        var redis = host.GetRequiredService<IDistributedCache>();
        for (var attempt = 0; attempt < 100; attempt++)
        {
            if (await redis.GetAsync(key, Ct) is { } bytes && (previous is null || !bytes.AsSpan().SequenceEqual(previous)))
            {
                return bytes;
            }

            await Task.Delay(50, Ct);
        }

        throw new TimeoutException($"Redis did not receive the entry {key} within 5 seconds.");
    }

    private ServiceProvider Host() => new ServiceCollection()
        .AddReadCache(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:redis"] = _redis.GetConnectionString() })
            .Build())
        .BuildServiceProvider();

    private static async Task<int> ReadAsync(ServiceProvider host, string key, Func<int> load) =>
        await host.GetRequiredService<ReadCache>().GetOrCreateAsync("test.redis", key, _ => ValueTask.FromResult(load()),
            TimeSpan.FromMinutes(5), ["redis-test"], Ct);
}
