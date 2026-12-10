using Microsoft.AspNetCore.Http;
using Microsoft.Net.Http.Headers;

namespace SmartSpare.Infrastructure.Http;

/// <summary>
/// HTTP revalidation of a record read that carries an <c>ETag</c> (ADR 0036): the response says <c>Cache-Control:
/// private, no-cache</c>, so a browser keeps it but asks again every time, and a GET whose <c>If-None-Match</c> names
/// the current version is answered <c>304 Not Modified</c> without a body. The version is the record's <c>xmin</c>, the
/// same value <c>If-Match</c> checks on writes, so a 304 can never hide a change.
/// </summary>
public static class ConditionalGet
{
    /// <summary>The cache policy of a versioned record: the user's own copy, revalidated on every use.</summary>
    public const string CacheControl = "private, no-cache";

    /// <summary>Whether <paramref name="request"/> is a GET or HEAD whose <c>If-None-Match</c> lists <paramref name="etag"/> (or <c>*</c>).</summary>
    public static bool IsNotModified(HttpRequest request, string etag)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentException.ThrowIfNullOrEmpty(etag);
        if (!HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method))
        {
            return false;
        }

        foreach (var value in request.Headers.IfNoneMatch)
        {
            foreach (var candidate in (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                // Weak comparison (RFC 9110 13.1.2): W/"8841" matches "8841".
                var tag = candidate.StartsWith("W/", StringComparison.Ordinal) ? candidate[2..] : candidate;
                if (tag == "*" || string.Equals(tag, etag, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>
    /// Writes the version headers and either 304 (the client's copy is current) or <paramref name="inner"/>. A response
    /// other than a GET/HEAD read (a 201 of a create) only gets the headers.
    /// </summary>
    public static Task ExecuteAsync(HttpContext httpContext, IResult inner, string etag)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(inner);
        httpContext.Response.Headers.ETag = etag;
        httpContext.Response.Headers[HeaderNames.CacheControl] = CacheControl;
        if (IsNotModified(httpContext.Request, etag))
        {
            httpContext.Response.StatusCode = StatusCodes.Status304NotModified;
            return Task.CompletedTask;
        }

        return inner.ExecuteAsync(httpContext);
    }
}
