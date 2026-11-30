using System.ComponentModel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Fleet.Domain;
using SmartSpare.Modules.Fleet.Domain.Machines;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Fleet.Features.ServiceWorks;

/// <summary>The service works a repair of one machine may choose (PR 7n2b, STAGE_7_PLAN 4.1 and 14.11).</summary>
internal sealed record LookupMachineServiceWorksQuery(long MachineId, string? Search, int Limit) : IQuery<IReadOnlyList<CatalogLookupItem>>;

/// <summary>
/// The repair form's works picker offers only what <c>POST /service-orders</c> accepts: active works that apply to the
/// machine's model or brand, or to any machine (<see cref="RepairWorks.Choosable"/>, the rules of the repair check).
/// </summary>
internal sealed class LookupMachineServiceWorksQueryHandler(FleetDbContext db)
    : IQueryHandler<LookupMachineServiceWorksQuery, IReadOnlyList<CatalogLookupItem>>
{
    public async Task<Result<IReadOnlyList<CatalogLookupItem>>> Handle(LookupMachineServiceWorksQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var machine = await (from m in db.Set<Machine>().AsNoTracking()
                             join mm in db.Set<MachineModel>() on m.ModelId equals mm.Id
                             where m.Id == query.MachineId
                             select new { m.ModelId, mm.BrandId })
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (machine is null)
        {
            return FleetErrors.MachineNotFound;
        }

        var works = db.Set<ServiceWork>().AsNoTracking().Where(RepairWorks.Choosable(machine.ModelId, machine.BrandId));
        if (query.Search?.Trim() is { Length: > 0 } text)
        {
            var pattern = "%" + text.Replace(@"\", @"\\", StringComparison.Ordinal).Replace("%", @"\%", StringComparison.Ordinal)
                .Replace("_", @"\_", StringComparison.Ordinal) + "%";
            works = works.Where(w => EF.Functions.ILike(w.Code, pattern) || EF.Functions.ILike(w.Name, pattern));
        }

        return await works.OrderBy(w => w.Code).Take(Math.Clamp(query.Limit, 1, CatalogLimits.MaxLookupLimit))
            .Select(w => new CatalogLookupItem(w.Id, w.Code, w.Name, null))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}

internal static class MachineServiceWorksEndpoint
{
    /// <summary>GET /api/v1/fleet/machines/{id}/service-works/lookup — the works a repair of the machine may choose.</summary>
    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapGet("/machines/{id:long}/service-works/lookup", async (
                [Description("Machine id.")] long id,
                [Description("Part of the operation code or name.")] string? search,
                [Description($"At most this many works (1 to 50, default 20).")] int? limit,
                IQueryHandler<LookupMachineServiceWorksQuery, IReadOnlyList<CatalogLookupItem>> handler,
                CancellationToken cancellationToken) =>
            {
                var text = search is { Length: > CatalogLimits.MaxSearchLength } ? search[..CatalogLimits.MaxSearchLength] : search;
                var result = await handler.Handle(
                    new LookupMachineServiceWorksQuery(id, text, limit ?? CatalogLimits.DefaultLookupLimit), cancellationToken).ConfigureAwait(false);
                return result.ToHttpResult();
            })
            .RequireAuthorization(Permissions.Fleet.ServiceWork.View)
            .WithTags("Service works")
            .WithName("LookupMachineServiceWorks")
            .WithSummary("Lists the service works a repair of the machine may choose.")
            .WithDescription(
                "The works picker of the repair form (STAGE_7_PLAN 4.1, 14.11): active works that apply to the machine's model or brand, "
                + "or to any machine, ordered by code, so it offers nothing POST /service-orders refuses (an archived work is 422 SS500, "
                + "one for another model or brand 422 Fleet.ServiceWorkNotApplicable). The search matches the code or the name. An "
                + "unknown machine is 404 Fleet.MachineNotFound. Permission Fleet.ServiceWork.View.")
            .Produces<IReadOnlyList<CatalogLookupItem>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new CatalogLookupItem(14, "ENG-OIL-500", "Engine oil and filter change, 500 h", null) })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(FleetErrors.MachineNotFound));
}
