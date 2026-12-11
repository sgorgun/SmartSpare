using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartSpare.Web.Client.Workers;

/// <summary>
/// The entry point the Web Worker calls (ADR 0037, #586): <c>wwwroot/js/csv-worker.js</c> starts the app's own .NET runtime
/// (<c>_framework/dotnet.js</c>, already in the browser's cache) inside the worker, then calls this <c>[JSExport]</c>
/// method, so the check runs off the UI thread. Strings in, JSON out: <c>[JSExport]</c> marshals primitives and strings.
/// </summary>
[SupportedOSPlatform("browser")]
public static partial class CsvCheckWorker
{
    [JSExport]
    public static string Check(string text, int maxRows) => JsonSerializer.Serialize(CsvCheck.Check(text, maxRows), CsvCheckJson.Default.CsvCheckResult);
}

/// <summary>The check's JSON, generated at build time so trimming keeps it.</summary>
[JsonSerializable(typeof(CsvCheckResult))]
[JsonSourceGenerationOptions(JsonSerializerDefaults.Web)]
public sealed partial class CsvCheckJson : JsonSerializerContext;
