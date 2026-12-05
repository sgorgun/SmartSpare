using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Persistence.IntegrationTests;

/// <summary>
/// The drain a job runs before it exits (#85, <c>ServiceHost</c> job mode) on real PostgreSQL: it delivers every due message
/// across several batches, and it ends when deliveries fail instead of claiming the same messages again.
/// </summary>
[Trait("Category", "Integration")]
[Collection(MigratedDatabaseGroup.Name)]
public sealed class OutboxDrainTests(MigratedDatabaseFixture db) : IAsyncLifetime
{
    private static readonly Guid[] MessageIds =
    [
        Guid.Parse("3c1f7a52-31a1-4b31-9d31-000000000851"),
        Guid.Parse("3c1f7a52-31a1-4b31-9d31-000000000852"),
        Guid.Parse("3c1f7a52-31a1-4b31-9d31-000000000853"),
    ];

    private readonly Recorder _publisher = new();
    private ServiceProvider _provider = null!;

    public async ValueTask InitializeAsync()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddModulePersistence<ProbeDbContext>(typeof(OutboxDrainTests).Assembly, db.AdminConnectionString, "iam", outboxSchema: "iam");
        services.AddSingleton<IIntegrationEventPublisher>(_publisher);
        services.AddOutboxDispatcher(o => o.BatchSize = 2);   // three messages: two batches
        _provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        foreach (var id in MessageIds)
        {
            await db.ScalarAsync<int>($$"""
                WITH m AS (INSERT INTO iam.outbox_message (id, occurred_at, type, payload)
                           VALUES ('{{id}}', now(), 'SmartSpare.Probe, SmartSpare.Probe', '{}') RETURNING 1)
                SELECT 0
                """);
        }
    }

    [Fact]
    public async Task A_drain_delivers_every_due_message_across_batches()
    {
        var dispatcher = _provider.GetServices<IHostedService>().OfType<OutboxDispatcher>().Single();

        var claimed = await dispatcher.DrainAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        claimed.ShouldBe(3);
        _publisher.Published.ShouldBe(MessageIds, ignoreOrder: true);
        (await db.ScalarAsync<long>($"SELECT count(*) FROM iam.outbox_message WHERE id IN ({Ids()}) AND processed_at IS NOT NULL")).ShouldBe(3);
    }

    [Fact]
    public async Task A_drain_ends_when_deliveries_fail_and_leaves_them_to_back_off()
    {
        _publisher.Down = true;
        var dispatcher = _provider.GetServices<IHostedService>().OfType<OutboxDispatcher>().Single();

        var claimed = await dispatcher.DrainAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

        // Each message was attempted once, then waits for its back-off: the drain did not spin on them.
        claimed.ShouldBe(3);
        (await db.ScalarAsync<long>(
            $"SELECT count(*) FROM iam.outbox_message WHERE id IN ({Ids()}) AND attempts = 1 AND processed_at IS NULL AND next_attempt_at > now()"))
            .ShouldBe(3);
    }

    private static string Ids() => string.Join(", ", MessageIds.Select(id => $"'{id}'"));

    public async ValueTask DisposeAsync()
    {
        await db.ScalarAsync<int>($"WITH d AS (DELETE FROM iam.outbox_message WHERE id IN ({Ids()}) RETURNING 1) SELECT 0");
        await _provider.DisposeAsync();
    }

    private sealed class Recorder : IIntegrationEventPublisher
    {
        public bool Down { get; set; }

        public List<Guid> Published { get; } = [];

        public Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
        {
            if (Down)
            {
                throw new InvalidOperationException("broker down");
            }

            lock (Published)
            {
                Published.Add(envelope.Id);
            }

            return Task.CompletedTask;
        }
    }
}
