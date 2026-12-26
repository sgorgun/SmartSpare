using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using Microsoft.Extensions.Logging;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// The warnings and errors a host under test logs, with their exceptions, so that an unexpected status says why (#661): a
/// response never carries the exception, and the database server is gone once the run has ended.
/// </summary>
internal sealed class ServerFailureLog : ILoggerProvider
{
    private readonly ConcurrentQueue<string> _entries = new();

    public ILogger CreateLogger(string categoryName) => new Logger(categoryName, _entries);

    public void Dispose()
    {
        // Nothing to release: the entries are read after the host has answered.
    }

    /// <summary>
    /// Requires <paramref name="expected"/>. Otherwise the failure shows the response's body, what the host logged, and the
    /// state of the shared PostgreSQL server at that moment: its connections and the end of its log.
    /// </summary>
    public async Task ShouldAnswerAsync(HttpResponseMessage response, HttpStatusCode expected, CancellationToken cancellationToken)
    {
        if (response.StatusCode == expected)
        {
            return;
        }

        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        var database = await HostDatabaseServer.DescribeAsync(cancellationToken);
        response.StatusCode.ShouldBe(expected,
            $"body: {body}{Environment.NewLine}host log:{Environment.NewLine}{string.Join(Environment.NewLine, _entries)}{Environment.NewLine}{database}");
    }

    private sealed class Logger(string category, ConcurrentQueue<string> entries) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel is >= LogLevel.Warning and < LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                entries.Enqueue(string.Create(CultureInfo.InvariantCulture,
                    $"{DateTime.UtcNow:HH:mm:ss.fff} {logLevel} {category}: {formatter(state, exception)} {exception}"));
            }
        }
    }
}
