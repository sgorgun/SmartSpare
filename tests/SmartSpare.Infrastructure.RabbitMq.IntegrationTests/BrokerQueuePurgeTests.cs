using System.Text;
using RabbitMQ.Client;

namespace SmartSpare.Infrastructure.RabbitMq.IntegrationTests;

/// <summary>
/// The demo refresh empties the broker's queues (STAGE_7_PLAN 14.18, ADR 0032): messages go, queues and their bindings
/// stay, so the services keep consuming after the refresh without redeclaring anything.
/// </summary>
[Trait("Category", "Integration")]
[Collection(BrokerGroup.Name)]
public sealed class BrokerQueuePurgeTests(BrokerFixture broker)
{
    [Fact]
    public async Task The_refresh_purges_every_queue_and_keeps_the_queues()
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var (queue, deadLetter) = ($"purge-{suffix}.consumer", $"purge-{suffix}.dead-letter");
        await using var connection = await new ConnectionFactory { Uri = new Uri(broker.ConnectionString) }.CreateConnectionAsync(Ct);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: Ct);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
        await channel.QueueDeclareAsync(deadLetter, durable: true, exclusive: false, autoDelete: false, cancellationToken: Ct);
        for (var i = 0; i < 3; i++)
        {
            await channel.BasicPublishAsync(string.Empty, queue, Encoding.UTF8.GetBytes("{}"), Ct);
        }

        await channel.BasicPublishAsync(string.Empty, deadLetter, Encoding.UTF8.GetBytes("{}"), Ct);
        (await WaitForCountAsync(channel, queue, 3)).ShouldBe(3u, "published before the refresh");
        (await WaitForCountAsync(channel, deadLetter, 1)).ShouldBe(1u);

        var purged = await BrokerQueuePurge.PurgeAllAsync(
            new RabbitMqOptions { ConnectionString = broker.ConnectionString, ManagementUrl = broker.ManagementUrl }, Ct);

        purged.ShouldBeGreaterThanOrEqualTo(2, "every queue of the vhost, these two among them");
        (await channel.MessageCountAsync(queue, Ct)).ShouldBe(0u);
        (await channel.MessageCountAsync(deadLetter, Ct)).ShouldBe(0u, "dead letters about wiped data go too");
        await channel.QueueDeclarePassiveAsync(queue, Ct);
    }

    /// <summary>The count once it reaches <paramref name="expected"/>, or the last one after five seconds (publishes are unconfirmed).</summary>
    private static async Task<uint> WaitForCountAsync(IChannel channel, string queue, uint expected)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        uint count;
        while ((count = await channel.MessageCountAsync(queue, Ct)) != expected && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(100, Ct);
        }

        return count;
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;
}
