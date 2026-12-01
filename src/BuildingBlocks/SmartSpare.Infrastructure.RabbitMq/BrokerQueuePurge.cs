using Microsoft.Extensions.Options;
using RabbitMQ.Client;

namespace SmartSpare.Infrastructure.RabbitMq;

/// <summary>
/// Empties every queue of the application's vhost, for the demo refresh (STAGE_7_PLAN 14.18, ADR 0032): a message in
/// flight about data the refresh wipes would fail in its consumer, be parked or dead-lettered, and raise an alert right
/// before a demo. The queues are listed through the management API (<see cref="BrokerManagementClient"/>, the same
/// credentials and vhost as the AMQP URL; on CloudAMQP the vhost is the application's own) and purged over one short
/// AMQP connection. Queues, exchanges and bindings stay; only messages go.
/// </summary>
public static class BrokerQueuePurge
{
    /// <summary>Purges every queue of the vhost and returns how many it purged.</summary>
    public static async Task<int> PurgeAllAsync(RabbitMqOptions options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(options);
        using var http = new HttpClient();
        BrokerManagementClient.Configure(http, options);
        var snapshot = await new BrokerManagementClient(http, Options.Create(options)).ReadAsync(cancellationToken).ConfigureAwait(false);
        if (snapshot.Queues.Count == 0)
        {
            return 0;
        }

        var factory = new ConnectionFactory
        {
            Uri = new Uri(options.ConnectionString ?? throw new InvalidOperationException("No AMQP URL in ConnectionStrings:messaging.")),
            ClientProvidedName = "smartspare-demo-refresh",
        };
        var connection = await factory.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using (connection.ConfigureAwait(false))
        {
            var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
            await using (channel.ConfigureAwait(false))
            {
                foreach (var queue in snapshot.Queues)
                {
                    await channel.QueuePurgeAsync(queue.Queue, cancellationToken).ConfigureAwait(false);
                }
            }
        }

        return snapshot.Queues.Count;
    }
}
