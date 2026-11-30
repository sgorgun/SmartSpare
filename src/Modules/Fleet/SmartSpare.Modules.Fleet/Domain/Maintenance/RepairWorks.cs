using SmartSpare.Modules.Fleet.Domain.ServiceOrders;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.Maintenance;

/// <summary>
/// The rules of a repair made of service works (STAGE_7_PLAN 4.3 item 4, PR 7m3a), as pure decisions over the works the
/// handler loaded: every requested work exists, is active and applies to the machine, and the repair's kit is the sum of
/// the works' standard kits unless the request gives its own lines. <c>fleet.trg_service_order_work_valid</c> repeats the
/// archived and scope rules in the database.
/// </summary>
internal static class RepairWorks
{
    public static readonly Error NotFound = Error.NotFound("Fleet.ServiceWorkNotFound", "A chosen service work does not exist.");

    public static readonly Error NotApplicable = Error.BusinessRule(
        "Fleet.ServiceWorkNotApplicable", "A chosen service work is for another model or brand than the machine's.");

    /// <summary>A work applies to any machine, to every machine of its brand, or to every machine of its model.</summary>
    public static bool AppliesTo(int? workModelId, short? workBrandId, int machineModelId, short machineBrandId) =>
        (workModelId is null || workModelId == machineModelId) && (workBrandId is null || workBrandId == machineBrandId);

    /// <summary>
    /// The works a repair of this machine may choose, as a query filter (PR 7n2b, plan 14.11): active and applying to the
    /// machine, the rules of <see cref="Check"/>, so the picker offers nothing the server refuses.
    /// </summary>
    public static System.Linq.Expressions.Expression<Func<ServiceWork, bool>> Choosable(int machineModelId, short machineBrandId) =>
        w => !w.IsArchived
             && (w.ModelId == null || w.ModelId == machineModelId)
             && (w.BrandId == null || w.BrandId == machineBrandId);

    /// <summary>The first rule the chosen works break, in this order: missing, archived, for another machine; or <see langword="null"/>.</summary>
    public static Error? Check(IReadOnlyCollection<int> requested, IReadOnlyCollection<ServiceWork> found, int machineModelId, short machineBrandId)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(found);
        if (requested.Any(id => found.All(w => w.Id != id)))
        {
            return NotFound;
        }

        // Named in the words of util.raise_archived_reference, which fleet.trg_service_order_work_valid raises (14.10).
        if (found.FirstOrDefault(w => w.IsArchived) is { } archived)
        {
            return CatalogErrors.ArchivedReference("service work", archived.Code);
        }

        return found.All(w => AppliesTo(w.ModelId, w.BrandId, machineModelId, machineBrandId)) ? null : NotApplicable;
    }

    /// <summary>The repair's kit: the works' standard kits summed per part, ordered by part.</summary>
    public static IReadOnlyList<ServiceOrderLineDraft> Kit(IEnumerable<ServiceWork> works)
    {
        ArgumentNullException.ThrowIfNull(works);
        return
        [
            .. works.SelectMany(w => w.Parts).GroupBy(p => p.PartId).OrderBy(g => g.Key)
                .Select(g => new ServiceOrderLineDraft(g.Key, g.Sum(p => p.Quantity))),
        ];
    }
}
