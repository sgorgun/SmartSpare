using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Fleet.Domain.Customers;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Domain.ServiceOrders;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence;

/// <summary>
/// The data access of the service order commands (STAGE_6_PLAN 3.2): the aggregate with its lines, the plan and part
/// checks, and <c>fleet.create_service_order_draft</c> for a planned service. Runs inside the command's transaction.
/// </summary>
internal sealed class ServiceOrderStore(FleetDbContext db)
{
    public Task<ServiceOrder?> TrackedAsync(long id, CancellationToken cancellationToken) =>
        db.Set<ServiceOrder>().Include(o => o.Lines).SingleOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<bool> ExistsAsync(long id, CancellationToken cancellationToken) =>
        db.Set<ServiceOrder>().AnyAsync(o => o.Id == id, cancellationToken);

    public Task<ServiceOrder> ReadAsync(long id, CancellationToken cancellationToken) =>
        db.Set<ServiceOrder>().AsNoTracking().Include(o => o.Lines).SingleAsync(o => o.Id == id, cancellationToken);

    public Task<Machine?> MachineAsync(long id, CancellationToken cancellationToken) =>
        db.Set<Machine>().AsNoTracking().SingleOrDefaultAsync(m => m.Id == id, cancellationToken);

    public Task<MaintenancePlan?> PlanAsync(int id, CancellationToken cancellationToken) =>
        db.Set<MaintenancePlan>().AsNoTracking().SingleOrDefaultAsync(p => p.Id == id && p.IsActive, cancellationToken);

    /// <summary>
    /// The kit of a maintenance plan, quantity by part (empty for a repair order, <paramref name="planId"/> null); read whether
    /// or not the plan is still active, because an order drafted from it keeps its kit.
    /// </summary>
    public async Task<IReadOnlyDictionary<long, decimal>> PlanKitAsync(int? planId, CancellationToken cancellationToken) =>
        planId is null
            ? new Dictionary<long, decimal>()
            : await db.Set<MaintenancePlanPart>().AsNoTracking().Where(p => p.MaintenancePlanId == planId)
                .GroupBy(p => p.PartId).Select(g => new { PartId = g.Key, Quantity = g.Sum(p => p.Quantity) })
                .ToDictionaryAsync(p => p.PartId, p => p.Quantity, cancellationToken).ConfigureAwait(false);

    /// <summary>
    /// Whether Fleet's warehouse copy says the hub is archived (ADR 0029); a hub missing from the copy is not known to be
    /// archived. <c>trg_service_order_hub_not_archived</c> applies the same rule in the database.
    /// </summary>
    public Task<bool> HubArchivedAsync(short warehouseId, CancellationToken cancellationToken) =>
        db.Set<WarehouseSnapshot>().AnyAsync(w => w.WarehouseId == warehouseId && w.IsArchived, cancellationToken);

    /// <summary>The service works among <paramref name="ids"/>, each with its standard kit (PR 7m3a).</summary>
    public async Task<IReadOnlyList<ServiceWork>> ServiceWorksAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
        await db.Set<ServiceWork>().AsNoTracking().Where(w => ids.Contains(w.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>The brand of a machine model, for the scope of service works.</summary>
    public Task<short> BrandOfModelAsync(int modelId, CancellationToken cancellationToken) =>
        db.Set<MachineModel>().AsNoTracking().Where(m => m.Id == modelId).Select(m => m.BrandId).SingleAsync(cancellationToken);

    /// <summary>Records the works of a repair with their norm hours of today (<c>fleet.service_order_work</c>).</summary>
    public void AddWorks(long orderId, IEnumerable<ServiceWork> works) =>
        db.AddRange(works.Select(w => new ServiceOrderWork { ServiceOrderId = orderId, ServiceWorkId = w.Id, NormHours = w.NormHours }));

    /// <summary>The parts among <paramref name="partIds"/> that Fleet's catalogue copy knows, with their OEM number and archive state.</summary>
    public async Task<IReadOnlyDictionary<long, ChosenReference>> PartReferencesAsync(IReadOnlyCollection<long> partIds, CancellationToken cancellationToken) =>
        await db.Set<PartSnapshot>().AsNoTracking().Where(p => partIds.Contains(p.PartId))
            .ToDictionaryAsync(p => p.PartId, p => new ChosenReference("part", p.OemPartNumber, !p.IsActive), cancellationToken).ConfigureAwait(false);

    /// <summary>The customer of a machine as a chosen reference: its code (never the name, which is personal data) and archive state.</summary>
    public Task<ChosenReference> CustomerAsync(long customerId, CancellationToken cancellationToken) =>
        db.Set<Customer>().AsNoTracking().Where(c => c.Id == customerId)
            .Select(c => new ChosenReference("customer", c.Code, c.IsArchived)).SingleAsync(cancellationToken);

    /// <summary><c>fleet.create_service_order_draft</c>: the order and its kit from the plan, at threshold <paramref name="due"/>.</summary>
    public async Task<long> DraftFromPlanAsync(long machineId, int planId, decimal due, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<long>(
                "SELECT fleet.create_service_order_draft(@machine, @plan, @due) AS \"Value\"",
                new NpgsqlParameter<long>("machine", machineId), new NpgsqlParameter<int>("plan", planId), new NpgsqlParameter<decimal>("due", due))
            .ToListAsync(cancellationToken).ConfigureAwait(false)).Single();

    /// <summary><c>fleet.complete_service_order</c>: closes the order (role check and state guard in the database).</summary>
    public Task CompleteAsync(long id, decimal engineHours, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT fleet.complete_service_order(@order, @hours)",
            [new NpgsqlParameter<long>("order", id), new NpgsqlParameter<decimal>("hours", engineHours)],
            cancellationToken);

    /// <summary><c>fleet.cancel_service_order</c>: cancels the order (role check and status guard in the database).</summary>
    public Task CancelAsync(long id, string reason, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            "SELECT fleet.cancel_service_order(@order, @reason)",
            [new NpgsqlParameter<long>("order", id), new NpgsqlParameter<string>("reason", reason)],
            cancellationToken);

    public void Add(ServiceOrder order) => db.Add(order);
}
