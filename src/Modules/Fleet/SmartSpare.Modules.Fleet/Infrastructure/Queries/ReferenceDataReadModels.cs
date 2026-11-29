using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Fleet.Features.ReferenceData;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>Reads <c>ref.machine_type</c>, the Platform reference data that machine models refer to.</summary>
internal sealed class ListMachineTypesQueryHandler(FleetDbContext db) : IQueryHandler<ListMachineTypesQuery, IReadOnlyList<MachineTypeDto>>
{
    public async Task<Result<IReadOnlyList<MachineTypeDto>>> Handle(ListMachineTypesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<Row>("SELECT id, code, name FROM ref.machine_type ORDER BY name, code")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<MachineTypeDto> types = [.. rows.Select(r => new MachineTypeDto(r.Id, r.Code, r.Name))];
        return Result.Success(types);
    }

    internal sealed record Row(short Id, string Code, string Name);
}

/// <summary>Reads <c>ref.operating_condition</c>, the Platform reference data that machines refer to.</summary>
internal sealed class ListOperatingConditionsQueryHandler(FleetDbContext db) : IQueryHandler<ListOperatingConditionsQuery, IReadOnlyList<OperatingConditionDto>>
{
    public async Task<Result<IReadOnlyList<OperatingConditionDto>>> Handle(ListOperatingConditionsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var rows = await db.Database.SqlQueryRaw<Row>(
                "SELECT id, code, name, interval_factor FROM ref.operating_condition ORDER BY interval_factor DESC, code")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<OperatingConditionDto> conditions = [.. rows.Select(r => new OperatingConditionDto(r.Id, r.Code, r.Name, r.IntervalFactor))];
        return Result.Success(conditions);
    }

    internal sealed record Row(short Id, string Code, string Name, decimal IntervalFactor);
}
