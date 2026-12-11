namespace SmartSpare.Web.Client.Http;

/// <summary>
/// Whether an API request has been waiting longer than <see cref="SlowRequestHandler.Threshold"/> (ADR 0009 amendment 4).
/// In Azure every service scales to zero, so the first request to a module can wait up to about 30 seconds while its
/// service starts; <see cref="Layout.ServiceWaitBanner"/> then says so instead of leaving an empty table or a silent spinner.
/// Scoped: one per browser session.
/// </summary>
public sealed class ServiceWaitState
{
    private int _waiting;

    /// <summary>Raised whenever <see cref="IsWaiting"/> may have changed.</summary>
    public event Action? Changed;

    public bool IsWaiting => Volatile.Read(ref _waiting) > 0;

    internal void Begin()
    {
        Interlocked.Increment(ref _waiting);
        Changed?.Invoke();
    }

    internal void End()
    {
        Interlocked.Decrement(ref _waiting);
        Changed?.Invoke();
    }
}

/// <summary>
/// Marks a request as waiting on a starting service once it has run for <see cref="Threshold"/>, and clears the mark when
/// it ends, whatever the outcome. A request that answers sooner never shows anything.
/// </summary>
public sealed class SlowRequestHandler(ServiceWaitState state, TimeProvider time) : DelegatingHandler
{
    /// <summary>A warm service answers well within this; a longer wait is almost always a cold start.</summary>
    public static readonly TimeSpan Threshold = TimeSpan.FromSeconds(3);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var marked = 0;
        using var timer = time.CreateTimer(
            _ =>
            {
                if (Interlocked.Exchange(ref marked, 1) == 0)
                {
                    state.Begin();
                }
            },
            null, Threshold, Timeout.InfiniteTimeSpan);
        try
        {
            return await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            timer.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
            if (Interlocked.Exchange(ref marked, 2) == 1)
            {
                state.End();
            }
        }
    }
}
