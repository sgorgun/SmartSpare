using System.IO.Compression;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Extensions.DependencyInjection;

namespace SmartSpare.Bff;

/// <summary>
/// Brotli or gzip for the JSON of <c>/api</c> (#582): Lighthouse found the recommendations list (98 KiB) and the parts
/// page's data sent uncompressed. Only <c>/api</c> and only JSON. The pages and <c>/bff</c> stay uncompressed on purpose:
/// they carry the antiforgery token, and compressing a secret together with text an attacker can influence opens it to
/// BREACH. The API's JSON carries no token or secret (the session cookie is a header, never in a body). Static files are
/// compressed at build time by <c>MapStaticAssets</c> and are not touched here.
/// </summary>
public static class ApiResponseCompression
{
    public static readonly string[] MimeTypes = ["application/json", "application/problem+json"];

    public static IServiceCollection AddApiResponseCompression(this IServiceCollection services)
    {
        services.AddResponseCompression(options =>
        {
            options.EnableForHttps = true;
            options.MimeTypes = MimeTypes;
            options.Providers.Add<BrotliCompressionProvider>();
            options.Providers.Add<GzipCompressionProvider>();
        });
        // Fastest: the payloads are small, and the CPU of a scale-to-zero container is better spent answering.
        services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Fastest);
        return services;
    }

    /// <summary>Compresses the responses of <c>/api</c> only; call before the endpoints are mapped.</summary>
    public static IApplicationBuilder UseApiResponseCompression(this IApplicationBuilder app) =>
        app.UseWhen(context => context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase),
            branch => branch.UseResponseCompression());
}
