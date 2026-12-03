using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Contracts;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;
using SmartSpare.Modules.Forecasting.Contracts;

namespace SmartSpare.Modules.Fleet.Features.Planning;

/// <summary>An active plan on a machine in service, with where the machine is based and what it is (for the attach rate).</summary>
internal sealed record PlannedMachine(long MachineId, short WarehouseId, int ModelId, short BrandId, short MachineTypeId, int PlanId, MaintenanceDueInput Input);

/// <summary>One part of a plan's kit.</summary>
internal sealed record KitPart(long PartId, decimal Quantity);

/// <summary>The kit quantity of an open service order of a plan that is not held yet.</summary>
internal sealed record OpenOrderKitLine(short WarehouseId, long MachineId, int ModelId, long PartId, decimal Quantity);

/// <summary>Everything Fleet reads for a planning snapshot as of its moment (<see cref="MaintenanceSnapshotReader"/>).</summary>
internal sealed record MaintenanceSnapshotData(
    IReadOnlyList<short> ActiveHubs,
    IReadOnlyList<PlannedMachine> Plans,
    IReadOnlyDictionary<int, IReadOnlyList<KitPart>> Kits,
    IReadOnlyList<OpenOrderKitLine> OpenOrders,
    IReadOnlyDictionary<(short BrandId, short MachineTypeId), int> CompletedPlannedOrders);

/// <summary>
/// The maintenance answer to a planning snapshot (STAGE_8_PLAN 2.3, 14.3, PR 8g1b1): per active hub, the kits of every service
/// the plans of its machines are projected to fall due within the horizon (<see cref="MaintenanceProjection"/>), calibrated by
/// the attach rate of the machine's brand × type, plus the unheld kit of open service orders (rate 1); per part, ISO week and
/// source, with the machines counted and named by model only. A service already overdue at the snapshot falls in its week.
/// </summary>
internal static class MaintenanceSnapshotAnswer
{
    public static IReadOnlyList<MaintenanceDemandCaptured> Events(PlanningSnapshotRequested request, MaintenanceSnapshotData data, DateTimeOffset capturedAt)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(data);
        var asOf = DateOnly.FromDateTime(request.AsOf.UtcDateTime);
        var horizonEnd = asOf.AddDays(7 * request.HorizonWeeks);
        var rates = Rates(data, asOf);
        var lines = new Dictionary<(short Hub, long Part, DateOnly Week, string Source), Accumulated>();

        foreach (var plan in data.Plans)
        {
            var kit = data.Kits.GetValueOrDefault(plan.PlanId, []);
            if (kit.Count == 0)
            {
                continue;
            }

            var rate = rates.ByGroup.TryGetValue((plan.BrandId, plan.MachineTypeId), out var r) ? r : rates.Overall;
            foreach (var dueOn in MaintenanceProjection.ProjectOccurrences(plan.Input, asOf, horizonEnd).Select(o => o.DueOn))
            {
                var week = WeekOf(dueOn < asOf ? asOf : dueOn);
                foreach (var part in kit)
                {
                    Add(lines, (plan.WarehouseId, part.PartId, week, MaintenanceDemandSources.Projected), part.Quantity, rate, plan.MachineId, plan.ModelId);
                }
            }
        }

        foreach (var order in data.OpenOrders.Where(o => o.Quantity > 0))
        {
            Add(lines, (order.WarehouseId, order.PartId, WeekOf(asOf), MaintenanceDemandSources.OpenOrder), order.Quantity, 1m, order.MachineId, order.ModelId);
        }

        var byHub = lines.ToLookup(l => l.Key.Hub);
        return
        [
            .. data.ActiveHubs.Order().Select(hub => new MaintenanceDemandCaptured(
                request.SnapshotId, hub, request.AsOf, capturedAt,
                [
                    .. byHub[hub].OrderBy(l => l.Key.Part).ThenBy(l => l.Key.Week).ThenBy(l => l.Key.Source, StringComparer.Ordinal)
                        .Select(l => l.Value.ToLine(l.Key.Part, l.Key.Week, l.Key.Source)),
                ])),
        ];
    }

    /// <summary>The attach rates as of the snapshot: due events over the 52 weeks before it, against the planned orders completed in them.</summary>
    public static (IReadOnlyDictionary<(short BrandId, short MachineTypeId), decimal> ByGroup, decimal Overall) Rates(MaintenanceSnapshotData data, DateOnly asOf)
    {
        ArgumentNullException.ThrowIfNull(data);
        var from = asOf.AddDays(-(int)AttachRate.Window.TotalDays);
        var groups = data.Plans
            .GroupBy(p => (p.BrandId, p.MachineTypeId))
            .ToDictionary(
                g => g.Key,
                g => (DueEvents: g.Sum(p => MaintenanceProjection.DueEventsBetween(p.Input, from, asOf)), Completed: data.CompletedPlannedOrders.GetValueOrDefault(g.Key)));
        return AttachRate.Calculate(groups);
    }

    /// <summary>The Monday of the ISO week of <paramref name="day"/>.</summary>
    public static DateOnly WeekOf(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));

    private static void Add(
        Dictionary<(short, long, DateOnly, string), Accumulated> lines, (short, long, DateOnly, string) key, decimal quantity, decimal rate, long machine, int model)
    {
        if (!lines.TryGetValue(key, out var line))
        {
            line = new Accumulated();
            lines[key] = line;
        }

        line.Uncalibrated += quantity;
        line.Calibrated += quantity * rate;
        line.Machines.Add(machine);
        line.Models.Add(model);
    }

    private sealed class Accumulated
    {
        public decimal Uncalibrated { get; set; }

        public decimal Calibrated { get; set; }

        public HashSet<long> Machines { get; } = [];

        public SortedSet<int> Models { get; } = [];

        public MaintenanceDemandLine ToLine(long part, DateOnly week, string source) => new(
            part, week, decimal.Round(Calibrated, 3, MidpointRounding.AwayFromZero), decimal.Round(Uncalibrated, 3, MidpointRounding.AwayFromZero),
            Uncalibrated > 0 ? decimal.Round(Calibrated / Uncalibrated, 4, MidpointRounding.AwayFromZero) : 1m, source, Machines.Count, [.. Models]);
    }
}

/// <summary>
/// Answers <see cref="PlanningSnapshotRequested"/> with the maintenance demand of every active hub (STAGE_8_PLAN 2.3, PR 8g1b1),
/// as of the snapshot's moment, so a backtest snapshot of a past origin sees only what was known then. One
/// <see cref="MaintenanceDemandCaptured"/> per hub goes to the outbox in the inbox's transaction.
/// </summary>
[IntegrationEventConsumer(Name)]
internal sealed class CaptureMaintenanceDemandConsumer(MaintenanceSnapshotReader reader, IUnitOfWork<FleetDbContext> unitOfWork, TimeProvider time)
    : IIntegrationEventConsumer<PlanningSnapshotRequested>
{
    public const string Name = "fleet.planning-snapshot";

    public async Task Handle(PlanningSnapshotRequested integrationEvent, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(integrationEvent);
        var data = await reader.LoadAsync(integrationEvent.AsOf, cancellationToken).ConfigureAwait(false);
        foreach (var answer in MaintenanceSnapshotAnswer.Events(integrationEvent, data, time.GetUtcNow()))
        {
            unitOfWork.AddIntegrationEvent(answer);
        }
    }
}
