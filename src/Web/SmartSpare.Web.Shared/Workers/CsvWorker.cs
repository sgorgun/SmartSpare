using System.Diagnostics;
using System.Text.Json;
using Microsoft.JSInterop;

namespace SmartSpare.Web.Client.Workers;

/// <summary>Where the check ran and how long it took, for the panel and the measurement (#586).</summary>
public sealed record CsvCheckRun(CsvCheckResult Result, bool InWorker, TimeSpan Elapsed);

/// <summary>
/// Runs <see cref="CsvCheck"/> in a Web Worker (#586, ADR 0037): the module <c>csv-worker-client.js</c> starts the worker
/// once and passes the file's text to it; the UI thread only awaits the answer. If the worker cannot start (an old browser,
/// a test host without JavaScript), the same check runs here, so the panel never depends on the worker to work.
/// </summary>
public sealed class CsvWorker(IJSRuntime js) : IAsyncDisposable
{
    private const string Module = "./_content/SmartSpare.Web.Shared/js/csv-worker-client.js";

    private IJSObjectReference? _module;

    public async Task<CsvCheckRun> CheckAsync(string text, int maxRows, CancellationToken cancellationToken = default)
    {
        var started = Stopwatch.GetTimestamp();
        try
        {
            if (OperatingSystem.IsBrowser())
            {
                _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, Module);
                var json = await _module.InvokeAsync<string>("check", cancellationToken, text, maxRows);
                if (JsonSerializer.Deserialize(json, CsvCheckJson.Default.CsvCheckResult) is { } result)
                {
                    return new CsvCheckRun(result, true, Stopwatch.GetElapsedTime(started));
                }
            }
        }
        catch (JSException)
        {
            // The worker could not start or failed: check here instead.
        }

        return new CsvCheckRun(CsvCheck.Check(text, maxRows), false, Stopwatch.GetElapsedTime(started));
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("stop");
                await _module.DisposeAsync();
            }
            catch (JSDisconnectedException)
            {
                // The page is closing; the browser ends the worker with it.
            }
        }
    }
}
