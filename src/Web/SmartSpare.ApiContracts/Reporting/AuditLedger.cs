using System.ComponentModel;
using System.Globalization;
using FluentValidation;

namespace SmartSpare.ApiContracts.Reporting;

/// <summary>Limits and values of the audit ledger (STAGE_9_PLAN 3, UC08, US18).</summary>
public static class AuditLedgerSearch
{
    public const int DefaultPageSize = 50;
    public const int MaxPageSize = 200;
    public const int MaxFilterLength = 80;

    /// <summary>The audited operations (values of <c>action</c>).</summary>
    public static IReadOnlyList<string> Actions { get; } = ["INSERT", "UPDATE", "DELETE"];

    /// <summary>The keyset cursor of the next page: the last entry's time (UTC ticks) and id, as "ticks.id".</summary>
    public static string Cursor(DateTimeOffset occurredAt, long id) =>
        string.Create(CultureInfo.InvariantCulture, $"{occurredAt.UtcTicks}.{id}");

    /// <summary>Reads a cursor written by <see cref="Cursor"/>; false for anything else.</summary>
    public static bool TryReadCursor(string? cursor, out DateTimeOffset occurredAt, out long id)
    {
        occurredAt = default;
        id = 0;
        var parts = cursor?.Split('.');
        if (parts is not { Length: 2 }
            || !long.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out id)
            || ticks < DateTimeOffset.MinValue.UtcTicks || ticks > DateTimeOffset.MaxValue.UtcTicks)
        {
            return false;
        }

        occurredAt = new DateTimeOffset(ticks, TimeSpan.Zero);
        return true;
    }
}

/// <summary>The filters of the audit ledger, shared by the API's query and the form (one set of rules).</summary>
public interface IAuditLedgerFilter
{
    string? Table { get; }
    string? Record { get; }
    string? Actor { get; }
    string? Action { get; }
    DateTimeOffset? From { get; }
    DateTimeOffset? To { get; }
    string? Cursor { get; }
    int? Limit { get; }
}

/// <summary>The filters of the audit ledger; every one is optional.</summary>
[Description("Filters of the audit ledger: table, record, actor login, operation and time range, with a keyset cursor.")]
public sealed record AuditLedgerQuery(
    [property: Description("Audited table, schema-qualified, for example inventory.warehouse.")] string? Table = null,
    [property: Description("The record's id as the audit stores it (text).")] string? Record = null,
    [property: Description("The actor's login (user name).")] string? Actor = null,
    [property: Description("INSERT, UPDATE or DELETE.")] string? Action = null,
    [property: Description("From this moment (inclusive).")] DateTimeOffset? From = null,
    [property: Description("Until this moment (exclusive).")] DateTimeOffset? To = null,
    [property: Description("The nextCursor of the previous page; omit for the newest entries.")] string? Cursor = null,
    [property: Description("Entries per page, 1 to 200 (default 50).")] int? Limit = null) : IAuditLedgerFilter;

/// <summary>One entry of the immutable audit ledger, with the actor's name masked to initials (STAGE_7_PLAN 14.7).</summary>
[Description("One audited change: who, when, what, the old and new value and the reason.")]
public sealed record AuditEntry(
    [property: Description("The audit entry's id.")] long Id,
    [property: Description("When the change happened.")] DateTimeOffset OccurredAt,
    [property: Description("INSERT, UPDATE or DELETE.")] string Action,
    [property: Description("Audited table, schema-qualified.")] string Table,
    [property: Description("The record's id.")] string RecordId,
    [property: Description("The columns an UPDATE changed; empty for INSERT and DELETE.")] IReadOnlyList<string> ChangedColumns,
    [property: Description("The row before the change as a JSON object; null for INSERT. Personal columns are never audited.")] string? OldValues,
    [property: Description("The row after the change as a JSON object; null for DELETE.")] string? NewValues,
    [property: Description("The reason given for the change, if any.")] string? Reason,
    [property: Description("The actor's name masked to initials (J. P.); null for a job or a direct database change.")] string? Actor,
    [property: Description("The actor's login; null for a job or a direct database change.")] string? UserName,
    [property: Description("The database login the change ran as.")] string DbRole);

/// <summary>A page of the audit ledger, newest first.</summary>
[Description("A page of the audit ledger, newest first, with the cursor of the next page.")]
public sealed record AuditLedgerPage(
    [property: Description("The entries, newest first.")] IReadOnlyList<AuditEntry> Entries,
    [property: Description("Pass as cursor for the next (older) page; null on the last page.")] string? NextCursor);

/// <summary>Checks the filters before the database sees them; the same rules in the form and the API.</summary>
public class AuditLedgerFilterValidator<T> : AbstractValidator<T>
    where T : IAuditLedgerFilter
{
    public AuditLedgerFilterValidator()
    {
        RuleFor(q => q.Table).MaximumLength(AuditLedgerSearch.MaxFilterLength)
            .WithMessage($"The table name is at most {AuditLedgerSearch.MaxFilterLength} characters.");
        RuleFor(q => q.Record).MaximumLength(AuditLedgerSearch.MaxFilterLength)
            .WithMessage($"The record id is at most {AuditLedgerSearch.MaxFilterLength} characters.");
        RuleFor(q => q.Actor).MaximumLength(AuditLedgerSearch.MaxFilterLength)
            .WithMessage($"The login is at most {AuditLedgerSearch.MaxFilterLength} characters.");
        RuleFor(q => q.Action).Must(a => a is null || AuditLedgerSearch.Actions.Contains(a))
            .WithMessage("The operation is INSERT, UPDATE or DELETE.");
        RuleFor(q => q.To).Must((q, to) => q.From is null || to is null || q.From < to)
            .WithMessage("The end of the time range must be after its start.");
        RuleFor(q => q.Cursor).Must(c => c is null || AuditLedgerSearch.TryReadCursor(c, out _, out _))
            .WithMessage("The cursor is not one this API returned.");
        RuleFor(q => q.Limit).InclusiveBetween(1, AuditLedgerSearch.MaxPageSize).When(q => q.Limit is not null)
            .WithMessage($"Entries per page are between 1 and {AuditLedgerSearch.MaxPageSize}.");
    }
}

/// <summary>The form's validator of the audit ledger filters.</summary>
public sealed class AuditLedgerQueryValidator : AuditLedgerFilterValidator<AuditLedgerQuery>;
