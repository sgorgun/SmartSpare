using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using SmartSpare.Infrastructure.Messaging.Outbox;

namespace SmartSpare.Infrastructure;

/// <summary>
/// A drain while the host's background loop delivers a batch (#528): the demo pipeline drains after each job and the next
/// job reads what the consumers wrote, so the drain must not return while the loop still holds messages it claimed.
/// </summary>
public sealed class OutboxDrainConcurrencyTests
{
    [Fact]
    public async Task A_drain_returns_only_after_the_batch_the_background_loop_holds_is_delivered()
    {
        var ct = TestContext.Current.CancellationToken;
        var store = new SkipLockedStore(["first", "second"]);
        var publisher = new HeldPublisher();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IOutboxStore>(store);
        services.AddSingleton<IIntegrationEventPublisher>(publisher);
        services.AddOutboxDispatcher(o => o.PollingInterval = TimeSpan.FromMilliseconds(10));
        await using var provider = services.BuildServiceProvider();
        var dispatcher = provider.GetServices<IHostedService>().OfType<OutboxDispatcher>().Single();

        await dispatcher.StartAsync(ct);
        await publisher.Holding.Task.WaitAsync(TimeSpan.FromSeconds(30), ct);   // the loop has claimed both and is delivering

        var drain = dispatcher.DrainAsync(TimeSpan.FromMinutes(1), ct);
        var first = await Task.WhenAny(drain, Task.Delay(TimeSpan.FromMilliseconds(300), ct));
        first.ShouldNotBe(drain, "nothing is left to claim, but the loop's batch is not delivered yet");

        publisher.Release();
        await drain.WaitAsync(TimeSpan.FromSeconds(30), ct);

        store.DeliveredWhenAsked().ShouldBe(["first", "second"], "when the drain returns, every due message has reached its consumers");
        await dispatcher.StopAsync(ct);
    }

    /// <summary>Claims as <c>FOR UPDATE SKIP LOCKED</c> does: a claimed message is invisible to every other pass until its batch ends.</summary>
    private sealed class SkipLockedStore(IEnumerable<string> pending) : IOutboxStore
    {
        private readonly Queue<string> _pending = new(pending);
        private readonly List<string> _delivered = [];

        public string Schema => "probe";

        public List<string> DeliveredWhenAsked()
        {
            lock (_delivered)
            {
                return [.. _delivered];
            }
        }

        public async Task<int> DispatchBatchAsync(
            IServiceProvider scopedServices, Func<OutboxEnvelope, CancellationToken, Task> publish, OutboxOptions options, CancellationToken cancellationToken)
        {
            List<string> batch;
            lock (_pending)
            {
                batch = [];
                while (batch.Count < options.BatchSize && _pending.TryDequeue(out var id))
                {
                    batch.Add(id);
                }
            }

            foreach (var id in batch)
            {
                await publish(new OutboxEnvelope(Guid.NewGuid(), id, "{}"), cancellationToken);
                lock (_delivered)
                {
                    _delivered.Add(id);
                }
            }

            return batch.Count;
        }

        public Task<OutboxStatus> GetStatusAsync(IServiceProvider scopedServices, CancellationToken cancellationToken) =>
            Task.FromResult(new OutboxStatus(Schema, 0, null));

        public Task<MessagePurge> PurgeAsync(
            IServiceProvider scopedServices, DateTimeOffset outboxBefore, DateTimeOffset inboxBefore, int batch, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
    }

    /// <summary>Holds the first delivery until the test releases it, as a slow consumer would.</summary>
    private sealed class HeldPublisher : IIntegrationEventPublisher
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Holding { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _release.TrySetResult();

        public async Task PublishAsync(OutboxEnvelope envelope, CancellationToken cancellationToken)
        {
            Holding.TrySetResult();
            await _release.Task.WaitAsync(cancellationToken);
        }
    }
}
