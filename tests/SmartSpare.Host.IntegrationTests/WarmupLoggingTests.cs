extern alias gateway;

using System.Collections.Concurrent;
using System.Net.Sockets;
using gateway::SmartSpare.Gateway;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Http.Resilience;
using Microsoft.Extensions.Logging;
using Polly.Telemetry;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The warm-up's expected failures (STAGE_8_PLAN 15.44 item 5): a sleeping service refuses the connection, and the
/// resilience pipeline of a warm-up client must not log that at Error, while every other client keeps its Error. The
/// pipelines are the real standard handler with the apps' cold-start settings, the destination refuses every call, and
/// the logs are captured as the logging providers receive them.
/// </summary>
[Trait("Category", "Integration")]
public sealed class WarmupLoggingTests
{
    private const string OtherClient = "identity";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(WarmupEndpoint.HttpClientName)]
    [InlineData(ServiceWakeUp.HttpClientName)]
    public async Task A_warm_up_client_logs_a_refused_connection_at_warning_and_other_clients_keep_error(string warmupClient)
    {
        var logs = new CapturedLogs();
        await using var provider = Services(logs, warmupClient, OtherClient);
        var clients = provider.GetRequiredService<IHttpClientFactory>();

        await Should.ThrowAsync<HttpRequestException>(() => clients.CreateClient(warmupClient).GetAsync(new Uri("http://inventory/health/ready"), Ct));
        await Should.ThrowAsync<HttpRequestException>(() => clients.CreateClient(OtherClient).GetAsync(new Uri("http://identity/health/ready"), Ct));

        var warmup = logs.Of($"{warmupClient}-standard");
        var other = logs.Of($"{OtherClient}-standard");
        warmup.ShouldNotBeEmpty();
        warmup.ShouldAllBe(level => level <= LogLevel.Warning);
        other.ShouldContain(LogLevel.Error);   // the library's own severity: the rule above is not a global downgrade
    }

    [Fact]
    public void Only_the_warm_up_pipelines_are_capped_at_warning()
    {
        WarmupEndpoint.ExpectedFailureSeverity("warmup-standard", ResilienceEventSeverity.Error).ShouldBe(ResilienceEventSeverity.Warning);
        WarmupEndpoint.ExpectedFailureSeverity("service-wake-up-standard", ResilienceEventSeverity.Critical).ShouldBe(ResilienceEventSeverity.Warning);
        WarmupEndpoint.ExpectedFailureSeverity("warmup-standard", ResilienceEventSeverity.Information).ShouldBe(ResilienceEventSeverity.Information);
        WarmupEndpoint.ExpectedFailureSeverity("identity-standard", ResilienceEventSeverity.Error).ShouldBe(ResilienceEventSeverity.Error);
        WarmupEndpoint.ExpectedFailureSeverity("warmupx-standard", ResilienceEventSeverity.Error).ShouldBe(ResilienceEventSeverity.Error);
        WarmupEndpoint.ExpectedFailureSeverity(null, ResilienceEventSeverity.Error).ShouldBe(ResilienceEventSeverity.Error);
    }

    /// <summary>The gateway's registrations that matter here: the warm-up (with its severity rule) and the resilience defaults.</summary>
    private static ServiceProvider Services(CapturedLogs logs, params string[] clientNames)
    {
        var services = new ServiceCollection();
        services.AddLogging(logging => logging.SetMinimumLevel(LogLevel.Trace).AddProvider(logs));
        services.AddWarmup();
        foreach (var name in clientNames)
        {
            services.AddHttpClient(name)
                .ConfigurePrimaryHttpMessageHandler(() => new RefusingHandler())
                .AddStandardResilienceHandler(options =>
                {
                    ColdStartTolerance.Configure(options);
                    options.Retry.Delay = TimeSpan.Zero;   // the retries themselves are not under test; keep the test fast
                });
        }

        return services.BuildServiceProvider();
    }

    /// <summary>A service at zero replicas: the connection is refused.</summary>
    private sealed class RefusingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("Connection refused", new SocketException((int)SocketError.ConnectionRefused));
    }

    /// <summary>Every log record of Polly's categories, with the formatted message, so a record can be tied to its pipeline.</summary>
    private sealed class CapturedLogs : ILoggerProvider
    {
        private readonly ConcurrentQueue<(LogLevel Level, string Message)> _records = new();

        public IReadOnlyList<LogLevel> Of(string pipelineName) =>
            [.. _records.Where(r => r.Message.Contains($"'{pipelineName}/", StringComparison.Ordinal)).Select(r => r.Level)];

        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _records);

        public void Dispose()
        {
        }

        private sealed class Logger(string category, ConcurrentQueue<(LogLevel, string)> records) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (category.StartsWith("Polly", StringComparison.Ordinal))
                {
                    records.Enqueue((logLevel, formatter(state, exception)));
                }
            }
        }
    }
}
