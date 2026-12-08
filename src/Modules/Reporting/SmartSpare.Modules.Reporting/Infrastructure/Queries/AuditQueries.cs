using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Reporting.Features.Audit;
using SmartSpare.Modules.Reporting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Reporting.Infrastructure.Queries;

/// <summary>
/// Reads one page of the audit ledger from <c>mart.audit_ledger(...)</c>, which checks <c>Audit.Log.View</c> in the database
/// too (SS301). Like the KPI read, it runs in a short rolled-back transaction so the session context reaches PostgreSQL
/// (STAGE_9_PLAN 8, R1). One row more than the page is read to know whether a next page exists.
/// </summary>
internal sealed class ListAuditLedgerQueryHandler(ReportingDbContext db) : IQueryHandler<ListAuditLedgerQuery, AuditLedgerPage>
{
    public async Task<Result<AuditLedgerPage>> Handle(ListAuditLedgerQuery query, CancellationToken cancellationToken)
    {
        var limit = query.Limit ?? AuditLedgerSearch.DefaultPageSize;
        DateTimeOffset? beforeAt = null;
        long? beforeId = null;
        if (AuditLedgerSearch.TryReadCursor(query.Cursor, out var at, out var id))
        {
            beforeAt = at;
            beforeId = id;
        }

        DateTimeOffset? from = query.From?.ToUniversalTime(), to = query.To?.ToUniversalTime();   // timestamptz takes UTC only
        var strategy = db.Database.CreateExecutionStrategy();
        var rows = await strategy.ExecuteAsync(async ct =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct).ConfigureAwait(false);
            var read = await db.Database.SqlQuery<AuditRow>(
                    $"""
                    SELECT id, occurred_at, action, table_name, record_id, changed_columns, old_values::text AS old_values,
                           new_values::text AS new_values, reason, user_name, actor_masked, db_role::text AS db_role
                    FROM mart.audit_ledger({query.Table}::text, {query.Record}::text, {query.Actor}::text, {query.Action}::text,
                                           {from}::timestamptz, {to}::timestamptz, {beforeAt}::timestamptz, {beforeId}::bigint,
                                           {limit + 1}::integer)
                    """)
                .ToListAsync(ct).ConfigureAwait(false);
            await transaction.RollbackAsync(ct).ConfigureAwait(false);   // a read: nothing to keep
            return read;
        }, cancellationToken).ConfigureAwait(false);

        var page = rows.Take(limit).Select(Entry).ToList();
        var next = rows.Count > limit ? AuditLedgerSearch.Cursor(page[^1].OccurredAt, page[^1].Id) : null;
        return new AuditLedgerPage(page, next);
    }

    private static AuditEntry Entry(AuditRow r) => new(
        r.Id, r.OccurredAt, r.Action, r.TableName, r.RecordId, r.ChangedColumns ?? [], r.OldValues, r.NewValues, r.Reason,
        r.ActorMasked, r.UserName, r.DbRole);

    /// <summary>A row of <c>mart.audit_ledger(...)</c>; columns map by snake_case.</summary>
    internal sealed record AuditRow(
        long Id, DateTimeOffset OccurredAt, string Action, string TableName, string RecordId, string[]? ChangedColumns,
        string? OldValues, string? NewValues, string? Reason, string? UserName, string? ActorMasked, string DbRole);
}
