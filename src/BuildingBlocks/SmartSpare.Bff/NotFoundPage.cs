using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSpare.Bff;

/// <summary>
/// An unknown page address answers with the application's own not-found page and status 404 (#662). Without it, a signed-in
/// person got raw ProblemDetails, and a visitor was sent to sign in for a page that doesn't exist.
/// </summary>
public static class NotFoundPage
{
    /// <summary>The route of the web client's not-found page.</summary>
    public const string Path = "/not-found";

    /// <summary>Addresses of machines, not people: an unknown one keeps its ProblemDetails (or its 401).</summary>
    private static readonly string[] MachinePaths =
        ["/api", "/bff", "/internal", "/openapi", "/scalar", "/health", "/_framework", "/_content", "/_blazor"];

    /// <summary>
    /// After routing and before authorization: a page address no endpoint matched continues as the not-found page. The
    /// endpoint is chosen here instead of by re-executing the pipeline, so the fallback policy (a signed-in user) never sees
    /// an unmatched address, the address stays in the browser, and the import map's CSP hash is this page's.
    /// </summary>
    public static IApplicationBuilder UseNotFoundPage(this IApplicationBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        return app.Use((context, next) =>
        {
            if (context.GetEndpoint() is null && IsPageAddress(context.Request)
                && context.RequestServices.GetService<EndpointDataSource>()?.Endpoints.OfType<RouteEndpoint>()
                    .FirstOrDefault(e => string.Equals("/" + e.RoutePattern.RawText?.TrimStart('/'), Path, StringComparison.OrdinalIgnoreCase)) is { } page)
            {
                context.SetEndpoint(page);

                // Not before the page is rendered: Blazor renders nothing for a response that is already a 404.
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode == StatusCodes.Status200OK)
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                    }

                    return Task.CompletedTask;
                });
            }

            return next(context);
        });
    }

    /// <summary>Whether a person's browser asks for a page: a read outside the machine addresses, not a missing file.</summary>
    internal static bool IsPageAddress(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return (HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
            && !MachinePaths.Any(path => request.Path.StartsWithSegments(path, StringComparison.OrdinalIgnoreCase))
            && (!System.IO.Path.HasExtension(request.Path.Value) || request.Headers.Accept.ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase));
    }
}
