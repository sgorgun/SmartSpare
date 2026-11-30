using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Domain.ServiceOrders;

/// <summary>
/// The active-entry rule of service orders (STAGE_7_PLAN 4.1, 14.9, 14.10, PR 7n1b), as pure decisions over the records
/// the handler loaded. The database repeats each rule with the same words (<c>fleet/0023</c>).
/// </summary>
internal static class OrderReferences
{
    /// <summary>
    /// The parts a write adds to an order: each must be in Fleet's part copy (<see cref="FleetErrors.UnknownPart"/>) and
    /// active there (SS500 naming the first inactive one, in the order requested).
    /// </summary>
    public static Error? CheckParts(IEnumerable<long> requested, IReadOnlyDictionary<long, ChosenReference> known)
    {
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(known);
        var chosen = new List<ChosenReference>();
        foreach (var partId in requested)
        {
            if (!known.TryGetValue(partId, out var part))
            {
                return FleetErrors.UnknownPart;
            }

            chosen.Add(part);
        }

        var active = ActiveReferences.Require(chosen);
        return active.IsFailure ? active.Error : null;
    }

    /// <summary>
    /// A new order's machine: it must not be decommissioned (SS102), and its customer must be active (SS500). An archived
    /// customer has only decommissioned machines (the customer archive guard), so the first rule usually answers; the
    /// second keeps the rule explicit, as the database does.
    /// </summary>
    public static Error? CheckMachine(bool machineInService, ChosenReference customer)
    {
        if (!machineInService)
        {
            return FleetErrors.MachineNotActive;
        }

        return customer.IsArchived ? CatalogErrors.ArchivedReference(customer.What, customer.Code) : null;
    }
}
