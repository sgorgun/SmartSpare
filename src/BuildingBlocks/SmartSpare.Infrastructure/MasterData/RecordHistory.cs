using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.Infrastructure.MasterData;

/// <summary>
/// Names of the people behind audit entries (account ids of <c>audit.audit_log.user_id</c>). A module with catalogues
/// registers an implementation over Identity's employee directory; ids it cannot name (the system user) are left out.
/// </summary>
public interface IActorNames
{
    Task<IReadOnlyDictionary<Guid, string>> FullNamesAsync(IReadOnlyCollection<Guid> userIds, CancellationToken cancellationToken);
}

/// <summary>
/// One page of a catalogue record's change history in plain words (ADR 0025, STAGE_7_PLAN 2.5), read through
/// <c>audit.record_history</c> in the module's connection: who (the colleague by first name and initial), what (each
/// changed field, old → new) and when.
/// </summary>
public static class RecordHistory
{
    private static readonly HashSet<string> TechnicalColumns = new(StringComparer.Ordinal) { "id", "created_at", "updated_at", "archived_at", "archived_by" };

    public static Task<PagedResponse<RecordHistoryEntry>> ReadAsync(
        DbContext db, IActorNames names, string table, string recordId, int page, int pageSize,
        IReadOnlyDictionary<string, string> labels, CancellationToken cancellationToken) =>
        ReadAsync(db, names, table, recordId, page, pageSize, labels, NoHiddenColumns, cancellationToken);

    /// <summary>
    /// As above, leaving out <paramref name="hiddenColumns"/> as well, e.g. the account ids of a document whose entry
    /// already names who acted (the purchase order, PR 7r1).
    /// </summary>
    public static async Task<PagedResponse<RecordHistoryEntry>> ReadAsync(
        DbContext db, IActorNames names, string table, string recordId, int page, int pageSize,
        IReadOnlyDictionary<string, string> labels, IReadOnlySet<string> hiddenColumns, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hiddenColumns);
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(labels);
        var rows = await db.Database.SqlQueryRaw<HistoryRow>(
                // Column names in snake_case: the module contexts map every type, this one too, by that convention.
                "SELECT occurred_at, action, user_id, changed_columns, old_values::text AS old_values, new_values::text AS new_values, "
                + "reason, total_count FROM audit.record_history({0}, {1}, {2}, {3})",
                table, recordId, page, pageSize)
            .ToListAsync(cancellationToken).ConfigureAwait(false);

        var userIds = rows.Where(r => r.UserId is not null).Select(r => r.UserId!.Value).Distinct().ToArray();
        var actors = userIds.Length == 0 ? new Dictionary<Guid, string>() : await names.FullNamesAsync(userIds, cancellationToken).ConfigureAwait(false);
        var entries = rows.Select(r => new RecordHistoryEntry(
                r.OccurredAt,
                ActionOf(r),
                r.UserId is { } id && actors.TryGetValue(id, out var name) ? ShortName(name) : null,
                ChangesOf(r, labels, hiddenColumns),
                r.Reason))
            .ToList();
        return new PagedResponse<RecordHistoryEntry>(entries, page, pageSize, rows.Count == 0 ? 0 : (int)rows[0].TotalCount);
    }

    /// <summary>The display name of an anonymised employee in the employee copies (Identity's anonymisation).</summary>
    public const string AnonymisedEmployee = "Anonymised Employee";

    /// <summary>
    /// "Rasa Kazlauskienė" → "Rasa K." (the form the history panel shows). The history identifies which colleague did what,
    /// the employer's legitimate interest, so colleagues are not masked (product owner, 29 November 2026, plan 14.7); the
    /// masking rule protects external people, and the reporting role sees initials in its views. An anonymised employee
    /// stays "Anonymised Employee".
    /// </summary>
    public static string ShortName(string fullName)
    {
        ArgumentNullException.ThrowIfNull(fullName);
        if (string.Equals(fullName.Trim(), AnonymisedEmployee, StringComparison.Ordinal))
        {
            return AnonymisedEmployee;
        }

        var parts = fullName.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return parts.Length switch
        {
            0 => fullName,
            1 => parts[0],
            _ => $"{parts[0]} {char.ToUpper(parts[^1][0], CultureInfo.InvariantCulture)}.",
        };
    }

    private static string ActionOf(HistoryRow row)
    {
        if (row.Action == "INSERT")
        {
            return "created";
        }

        if (row.Action == "DELETE")
        {
            return "deleted";
        }

        if (row.ChangedColumns?.Contains("is_archived") == true && Values(row.NewValues).TryGetValue("is_archived", out var archived))
        {
            return archived == "true" ? "archived" : "restored";
        }

        return "changed";
    }

    private static readonly HashSet<string> NoHiddenColumns = new(StringComparer.Ordinal);

    private static List<RecordChange> ChangesOf(HistoryRow row, IReadOnlyDictionary<string, string> labels, IReadOnlySet<string> hidden)
    {
        var before = Values(row.OldValues);
        var after = Values(row.NewValues);
        var columns = row.Action == "UPDATE" ? row.ChangedColumns ?? [] : [.. after.Keys.Union(before.Keys, StringComparer.Ordinal)];
        return
        [
            .. columns.Where(c => !TechnicalColumns.Contains(c) && !hidden.Contains(c) && c != "is_archived")
                .Order(StringComparer.Ordinal)
                .Select(c => new RecordChange(
                    labels.TryGetValue(c, out var label) ? label : c.Replace('_', ' '),
                    before.GetValueOrDefault(c),
                    after.GetValueOrDefault(c))),
        ];
    }

    private static Dictionary<string, string?> Values(string? json)
    {
        if (string.IsNullOrEmpty(json))
        {
            return new(StringComparer.Ordinal);
        }

        using var document = JsonDocument.Parse(json);
        return document.RootElement.EnumerateObject().ToDictionary(
            p => p.Name,
            p => p.Value.ValueKind switch
            {
                JsonValueKind.Null => null,
                JsonValueKind.String => p.Value.GetString(),
                JsonValueKind.True => "true",
                JsonValueKind.False => "false",
                _ => p.Value.GetRawText(),
            },
            StringComparer.Ordinal);
    }

    /// <summary>A row of <c>audit.record_history</c>.</summary>
    internal sealed record HistoryRow(
        DateTimeOffset OccurredAt, string Action, Guid? UserId, string[]? ChangedColumns, string? OldValues, string? NewValues, string? Reason, long TotalCount);
}
