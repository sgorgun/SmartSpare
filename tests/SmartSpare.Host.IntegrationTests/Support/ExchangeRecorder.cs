using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// Records every request the single host answers during the tests, when <see cref="Variable"/> names a folder: method,
/// path, the endpoint's route pattern, the request body and <c>If-Match</c>, the status, the response body and the
/// <c>Location</c>, <c>ETag</c> and <c>Retry-After</c> headers, one JSON line per exchange. <c>tools/api_examples.py</c>
/// picks the examples of docs/api/examples from these records, so every example there is a real exchange
/// (docs/api/examples/README.md). Cookies and other headers are never recorded, and password fields of request bodies are
/// replaced by <c>&lt;password&gt;</c>. Without the variable nothing is registered, so the tests run exactly as before.
/// </summary>
internal sealed class ExchangeRecorder(string folder) : IStartupFilter
{
    public const string Variable = "SMARTSPARE_CAPTURE_EXAMPLES";

    private const int MaxBody = 256 * 1024;

    private static readonly Lock Gate = new();

    private static readonly UTF8Encoding NoBom = new(encoderShouldEmitUTF8Identifier: false);

    private static readonly string[] PasswordFields = ["password", "currentPassword", "newPassword"];

    private readonly string _file = Path.Combine(folder, $"exchanges-{Environment.ProcessId}.jsonl");

    public static string? Folder => Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } value ? value : null;

    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        Directory.CreateDirectory(folder);
        app.Use(RecordAsync);
        next(app);
    };

    private async Task RecordAsync(HttpContext http, RequestDelegate next)
    {
        if (!http.Request.Path.StartsWithSegments("/api", StringComparison.Ordinal)
            && !http.Request.Path.StartsWithSegments("/bff", StringComparison.Ordinal))
        {
            await next(http);
            return;
        }

        http.Request.EnableBuffering();
        var requestBody = await ReadTextAsync(http.Request.Body, http.Request.ContentType);
        http.Request.Body.Position = 0;

        var original = http.Response.Body;
        using var copy = new MemoryStream();
        http.Response.Body = new TeeStream(original, copy);
        try
        {
            await next(http);
        }
        finally
        {
            http.Response.Body = original;
        }

        var record = new JsonObject
        {
            ["test"] = TestContext.Current.Test?.TestDisplayName,
            ["method"] = http.Request.Method,
            ["path"] = http.Request.Path.Value + http.Request.QueryString.Value,
            ["route"] = (http.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText,
            ["ifMatch"] = Header(http.Request.Headers.IfMatch),
            ["requestContentType"] = http.Request.ContentType,
            ["requestBody"] = Redact(requestBody),
            ["status"] = http.Response.StatusCode,
            ["contentType"] = http.Response.ContentType,
            ["location"] = Header(http.Response.Headers.Location),
            ["etag"] = Header(http.Response.Headers.ETag),
            ["retryAfter"] = Header(http.Response.Headers.RetryAfter),
            ["responseBody"] = Text(copy.ToArray(), http.Response.ContentType),
        };
        var line = record.ToJsonString() + "\n";
        lock (Gate)
        {
            File.AppendAllText(_file, line, NoBom);
        }
    }

    private static string? Header(Microsoft.Extensions.Primitives.StringValues values) => values.Count == 0 ? null : values.ToString();

    private static async Task<string?> ReadTextAsync(Stream body, string? contentType)
    {
        using var buffer = new MemoryStream();
        await body.CopyToAsync(buffer);
        return Text(buffer.ToArray(), contentType);
    }

    /// <summary>The body as text, for JSON, CSV, plain text and multipart bodies up to <see cref="MaxBody"/> bytes.</summary>
    private static string? Text(byte[] bytes, string? contentType)
    {
        if (bytes.Length == 0 || bytes.Length > MaxBody || contentType is null
            || !(contentType.Contains("json", StringComparison.OrdinalIgnoreCase)
                || contentType.StartsWith("text/", StringComparison.OrdinalIgnoreCase)
                || contentType.StartsWith("multipart/", StringComparison.OrdinalIgnoreCase)))
        {
            return null;
        }

        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>A JSON body with every password field replaced; any other body unchanged.</summary>
    private static string? Redact(string? body)
    {
        if (body is null || !body.TrimStart().StartsWith('{'))
        {
            return body;
        }

        try
        {
            if (JsonNode.Parse(body) is not JsonObject json)
            {
                return body;
            }

            var changed = false;
            foreach (var name in PasswordFields.Where(json.ContainsKey))
            {
                json[name] = "<password>";
                changed = true;
            }

            return changed ? json.ToJsonString(new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }) : body;
        }
        catch (JsonException)
        {
            return body;
        }
    }

    /// <summary>Writes to the response and to a copy.</summary>
    private sealed class TeeStream(Stream inner, Stream copy) : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override void Flush() => inner.Flush();

        public override Task FlushAsync(CancellationToken cancellationToken) => inner.FlushAsync(cancellationToken);

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count)
        {
            inner.Write(buffer, offset, count);
            copy.Write(buffer, offset, count);
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await inner.WriteAsync(buffer, cancellationToken);
            await copy.WriteAsync(buffer, cancellationToken);
        }

        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
