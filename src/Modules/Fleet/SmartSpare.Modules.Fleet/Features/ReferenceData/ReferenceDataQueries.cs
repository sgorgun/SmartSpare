using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;

namespace SmartSpare.Modules.Fleet.Features.ReferenceData;

/// <summary>The machine types of the Platform reference data, for the machine model picker (PR 7l3a).</summary>
internal sealed record ListMachineTypesQuery : IQuery<IReadOnlyList<MachineTypeDto>>;

/// <summary>The operating conditions of the Platform reference data, for the machine editor (PR 7l3a).</summary>
internal sealed record ListOperatingConditionsQuery : IQuery<IReadOnlyList<OperatingConditionDto>>;

/// <summary>
/// Read-only lookups over the Platform reference tables that Fleet's catalogues refer to by id (STAGE_7_PLAN 12.6).
/// They are behind <see cref="Permissions.Fleet.MachineModel.View"/>, which every role holds, because every endpoint
/// checks a permission (ADR 0028).
/// </summary>
internal static class ReferenceDataEndpoints
{
    public static void Map(IEndpointRouteBuilder group)
    {
        group.MapGet("/machine-types", async (IQueryHandler<ListMachineTypesQuery, IReadOnlyList<MachineTypeDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListMachineTypesQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Fleet.MachineModel.View)
            .WithName("ListMachineTypes")
            .WithSummary("Lists the machine types a machine model can have.")
            .WithDescription(
                "The Platform reference data of machine types (ref.machine_type), ordered by name: the id that machine models "
                + "send as machineTypeId, the code and the name. Reference data is seeded with the database and is not changed "
                + "through the API. Permission Fleet.MachineModel.View.")
            .Produces<IReadOnlyList<MachineTypeDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new MachineTypeDto(2, "COMBINE", "Combine harvester") })
            .WithResponseExample(StatusCodes.Status401Unauthorized, FleetExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status403Forbidden, FleetExamples.Forbidden);

        group.MapGet("/operating-conditions", async (IQueryHandler<ListOperatingConditionsQuery, IReadOnlyList<OperatingConditionDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListOperatingConditionsQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Fleet.MachineModel.View)
            .WithName("ListOperatingConditions")
            .WithSummary("Lists the operating conditions a machine can have.")
            .WithDescription(
                "The Platform reference data of operating conditions (ref.operating_condition), mildest first: the id that "
                + "machines send as operatingConditionId, the code, the name and the factor applied to OEM engine-hour intervals "
                + "(MAINTENANCE_PLANNING.md). Reference data is seeded with the database and is not changed through the API. "
                + "Permission Fleet.MachineModel.View.")
            .Produces<IReadOnlyList<OperatingConditionDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new OperatingConditionDto(3, "SEVERE_DUST", "Severe dust (harvest, dry tillage)", 0.75m) })
            .WithResponseExample(StatusCodes.Status401Unauthorized, FleetExamples.Unauthorized)
            .WithResponseExample(StatusCodes.Status403Forbidden, FleetExamples.Forbidden);
    }
}
