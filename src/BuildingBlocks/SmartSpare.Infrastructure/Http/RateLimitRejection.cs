using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;

namespace SmartSpare.Infrastructure.Http;

/// <summary>
/// What every SmartSpare host does when a rate limit refuses a request (docs/api/concepts/rate-limits.md): the status-code
/// pages write the 429 ProblemDetails (SS-AUTH-005), and this adds <c>Retry-After</c>, the seconds until the window ends.
/// The BFF hosts and the services use the same handler, so a 429 carries it in both topologies (#567).
/// </summary>
public static class RateLimitRejection
{
    public static ValueTask AddRetryAfter(OnRejectedContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        return ValueTask.CompletedTask;
    }
}
