using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SmartSpare.Modules.Forecasting.Infrastructure.Queries;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Ml;

/// <summary>
/// The reproducibility record of a trained model (STAGE_8_PLAN 15.7, PR 8f2b2): the git commit the code was built from, the
/// SHA-256 of the training data and the seed. The same commit, data hash and seed give the same model hash (a test).
/// </summary>
internal static class Reproducibility
{
    /// <summary>
    /// The commit the module was built from: the SDK stamps it into the informational version ("1.0.0+&lt;sha&gt;") when the source
    /// is a git checkout; null when it is not (for example an image built without the repository's history).
    /// </summary>
    public static string? GitCommit { get; } = CommitOf(typeof(Reproducibility).Assembly);

    public static string? CommitOf(Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        return CommitOf(assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);
    }

    /// <summary>The commit of an informational version "1.0.0+&lt;sha&gt;": 7 to 40 lower-case hex digits after the '+', else null.</summary>
    public static string? CommitOf(string? informationalVersion)
    {
        var plus = informationalVersion?.IndexOf('+', StringComparison.Ordinal) ?? -1;
        var commit = plus >= 0 ? informationalVersion![(plus + 1)..] : null;
        return commit is { Length: >= 7 and <= 40 } && commit.All(char.IsAsciiHexDigitLower) ? commit : null;
    }

    /// <summary>
    /// The SHA-256 of the training snapshot: every series in its fixed order (hub, demand key, its descriptors and its weekly
    /// demand, in invariant notation), the first week of the window and the revision of the demand keys the series were pooled
    /// with. Any change of the data the model learns from changes it.
    /// </summary>
    public static string DataHash(IReadOnlyList<TrainingSeries> data, TrainingWindow window, long demandKeyRevision)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(window);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(string text) => sha.AppendData(Encoding.UTF8.GetBytes(text));
        Add(string.Create(CultureInfo.InvariantCulture, $"window {window.FirstWeek:yyyy-MM-dd} {window.Weeks}; keys {demandKeyRevision}\n"));
        foreach (var s in data)
        {
            Add(string.Create(CultureInfo.InvariantCulture, $"{s.WarehouseId} {s.GroupId} {s.Hub} {s.Brand} {s.Category}:"));
            Add(string.Join(',', s.Weekly.Select(v => v.ToString("R", CultureInfo.InvariantCulture))));
            Add("\n");
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }
}
