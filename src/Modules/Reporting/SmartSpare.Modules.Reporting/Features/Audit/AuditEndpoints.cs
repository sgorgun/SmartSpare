using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Reporting;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;

namespace SmartSpare.Modules.Reporting.Features.Audit;

/// <summary>The audit ledger across records (STAGE_9_PLAN 3, #307, UC08, US18): filtered, newest first, keyset-paged.</summary>
internal sealed record ListAuditLedgerQuery(
    string? Table, string? Record, string? Actor, string? Action, DateTimeOffset? From, DateTimeOffset? To, string? Cursor, int? Limit)
    : IQuery<AuditLedgerPage>, IAuditLedgerFilter;

/// <summary>The API's rules are the form's (<see cref="AuditLedgerFilterValidator{T}"/>).</summary>
internal sealed class ListAuditLedgerQueryValidator : AuditLedgerFilterValidator<ListAuditLedgerQuery>;

/// <summary><c>GET /api/v1/reporting/audit</c>, the audit ledger (STAGE_9_PLAN 3).</summary>
internal static class AuditEndpoints
{
    private static readonly AuditLedgerPage Example = new(
    [
        new(91234, new DateTimeOffset(2026, 12, 8, 9, 14, 2, TimeSpan.Zero), "UPDATE", "inventory.warehouse", "4", ["name"],
            """{"id": 4, "code": "PNV", "name": "Panevezys hub"}""", """{"id": 4, "code": "PNV", "name": "Panevėžys hub"}""",
            "Spelling of the hub's name", "R. K.", "rasa.kazlauskiene", "smartspare_api"),
    ], AuditLedgerSearch.Cursor(new DateTimeOffset(2026, 12, 8, 9, 14, 2, TimeSpan.Zero), 91234));

    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapGet("/audit", async (
                IQueryHandler<ListAuditLedgerQuery, AuditLedgerPage> handler,
                CancellationToken cancellationToken,
                [Description("Audited table, schema-qualified, for example inventory.warehouse.")] string? table = null,
                [Description("The record's id as the audit stores it.")] string? record = null,
                [Description("The actor's login.")] string? actor = null,
                [Description("INSERT, UPDATE or DELETE.")] string? action = null,
                [Description("From this moment (inclusive), ISO 8601.")] DateTimeOffset? from = null,
                [Description("Until this moment (exclusive), ISO 8601.")] DateTimeOffset? to = null,
                [Description("The nextCursor of the previous page; omit for the newest entries.")] string? cursor = null,
                [Description("Entries per page, 1 to 200 (default 50).")] int? limit = null) =>
                (await handler.Handle(new ListAuditLedgerQuery(table, record, actor, action, from, to, cursor, limit), cancellationToken)
                    .ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Audit.Log.View)
            .WithName("ListAuditLedger")
            .WithSummary("Browses the audit ledger across records, newest first.")
            .WithDescription(
                "The immutable audit trail (UC08, US18): who changed what and when, the old and new value as JSON objects, the "
                + "changed columns and the reason. Filtered by table, record, actor login, operation and time range; newest first, "
                + "keyset-paged on (occurredAt, id): pass nextCursor as cursor for the next page (null on the last). The actor's "
                + "name is masked to initials; personal columns are never audited. Reads mart.audit_ledger(), which checks the "
                + "permission in the database too (SS301). Permission Audit.Log.View (administrators and the sponsor).")
            .Produces<AuditLedgerPage>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status400BadRequest, OpenApiConventions.ValidationProblem(
                nameof(ListAuditLedgerQuery.Action), "The operation is INSERT, UPDATE or DELETE."));
}
