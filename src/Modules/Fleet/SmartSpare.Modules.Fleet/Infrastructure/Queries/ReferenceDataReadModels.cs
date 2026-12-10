using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Infrastructure.Caching;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Fleet.Features.ReferenceData;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>Reads <c>ref.machine_type</c>, the Platform reference data that machine models refer to; cached (ADR 0036).</summary>
internal sealed class ListMachineTypesQueryHandler(FleetDbContext db, ReadCache cache) : IQueryHandler<ListMachineTypesQuery, IReadOnlyList<MachineTypeDto>>
{
    public async Task<Result<IReadOnlyList<MachineTypeDto>>> Handle(ListMachineTypesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var types = await cache.GetAsync("machine-types", async ct =>
        {
            var rows = await db.Database.SqlQueryRaw<Row>("SELECT id, code, name FROM ref.machine_type ORDER BY name, code")
                .ToListAsync(ct).ConfigureAwait(false);
            return rows.Select(r => new MachineTypeDto(r.Id, r.Code, r.Name)).ToList();
        }, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<MachineTypeDto>>(types);
    }

    internal sealed record Row(short Id, string Code, string Name);
}

/// <summary>Reads <c>ref.operating_condition</c>, the Platform reference data that machines refer to; cached (ADR 0036).</summary>
internal sealed class ListOperatingConditionsQueryHandler(FleetDbContext db, ReadCache cache) : IQueryHandler<ListOperatingConditionsQuery, IReadOnlyList<OperatingConditionDto>>
{
    public async Task<Result<IReadOnlyList<OperatingConditionDto>>> Handle(ListOperatingConditionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var conditions = await cache.GetAsync("operating-conditions", async ct =>
        {
            var rows = await db.Database.SqlQueryRaw<Row>(
                    "SELECT id, code, name, interval_factor FROM ref.operating_condition ORDER BY interval_factor DESC, code")
                .ToListAsync(ct).ConfigureAwait(false);
            return rows.Select(r => new OperatingConditionDto(r.Id, r.Code, r.Name, r.IntervalFactor)).ToList();
        }, cancellationToken).ConfigureAwait(false);
        return Result.Success<IReadOnlyList<OperatingConditionDto>>(conditions);
    }

    internal sealed record Row(short Id, string Code, string Name, decimal IntervalFactor);
}
