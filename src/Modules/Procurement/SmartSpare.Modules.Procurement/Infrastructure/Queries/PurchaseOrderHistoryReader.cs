using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Procurement.Domain.PurchaseOrders;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Infrastructure.Queries;

internal sealed record GetPurchaseOrderHistoryQuery(long Id, int Page, int PageSize) : IQuery<PagedResponse<RecordHistoryEntry>>;

/// <summary>
/// The change history of one purchase order (PR 7r1, STAGE_7_PLAN 14.16) from the audit trail of its row, read through
/// <c>audit.record_history</c> like every catalogue's history: who submitted, released, approved, returned to draft,
/// exported or cancelled it, with the reason given, and who refreshed its prices (the line trigger rewrites the total on
/// the order row under the same reason). The account-id columns are left out: the entry already names who acted.
/// </summary>
internal sealed class PurchaseOrderHistoryReader(ProcurementDbContext db, IActorNames names)
    : IQueryHandler<GetPurchaseOrderHistoryQuery, PagedResponse<RecordHistoryEntry>>
{
    public const string AuditTable = "procurement.purchase_order";

    /// <summary>The order's columns in the words of the screen.</summary>
    public static readonly IReadOnlyDictionary<string, string> FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["number"] = "Number",
        ["supplier_id"] = "Supplier",
        ["warehouse_id"] = "Hub",
        ["status"] = "Status",
        ["is_urgent"] = "Urgent",
        ["urgent_reason"] = "Urgent reason",
        ["currency_code"] = "Currency",
        ["total_amount"] = "Total",
        ["expected_arrival_date"] = "Expected arrival",
        ["submitted_at"] = "Submitted",
        ["approved_at"] = "Approved",
        ["exported_at"] = "Sent to supplier",
        ["cancel_reason"] = "Cancel reason",
        ["approval_required"] = "Approval required",
        ["released_at"] = "Released",
        ["release_kind"] = "Release",
    };

    /// <summary>Account ids (named by the entry itself) and the internal revision counter.</summary>
    public static readonly IReadOnlySet<string> HiddenColumns = new HashSet<string>(StringComparer.Ordinal)
    {
        "created_by", "approved_by", "released_by", "revision",
    };

    public async Task<Result<PagedResponse<RecordHistoryEntry>>> Handle(GetPurchaseOrderHistoryQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.Page < 1 || query.PageSize is < 1 or > CatalogLimits.MaxPageSize)
        {
            return CatalogErrors.InvalidPaging;
        }

        if (!await db.Set<PurchaseOrder>().AsNoTracking().AnyAsync(o => o.Id == query.Id, cancellationToken).ConfigureAwait(false))
        {
            return OrderErrors.NotFound;
        }

        return await RecordHistory.ReadAsync(
                db, names, AuditTable, query.Id.ToString(System.Globalization.CultureInfo.InvariantCulture), query.Page, query.PageSize,
                FieldLabels, HiddenColumns, cancellationToken)
            .ConfigureAwait(false);
    }
}
