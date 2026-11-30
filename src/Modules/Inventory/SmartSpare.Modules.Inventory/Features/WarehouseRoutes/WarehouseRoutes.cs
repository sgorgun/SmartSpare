using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Domain.Transfers;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Inventory.Features.WarehouseRoutes;

internal static class RouteErrors
{
    public static readonly Error NotFound = Error.NotFound("Inventory.RouteNotFound", "There is no route between these warehouses in this direction.");

    public static readonly Error WarehouseNotFound = Error.NotFound("Inventory.WarehouseNotFound", "The warehouse does not exist.");

    public static readonly Error Exists = Error.Conflict("Inventory.RouteExists", "A route between these warehouses in this direction already exists.");

    /// <summary>SS501: open transfers between the same pair in the route's direction (the database answers the same).</summary>
    public static Error InUse(int openTransfers) => Error.Conflict(
        "SS501", $"The route cannot be changed while it is in use: {openTransfers} open transfer(s) between these warehouses in this direction.");
}

internal sealed record ListWarehouseRoutesQuery(short WarehouseId) : IQuery<IReadOnlyList<WarehouseRouteDto>>;

/// <summary>The routes a new transfer may use (plan 4.1, PR 7n2a): active routes between active warehouses.</summary>
internal sealed record ListTransferRoutesQuery : IQuery<IReadOnlyList<TransferRouteOption>>;

internal sealed record CreateWarehouseRouteCommand(WarehouseRouteCreate Request) : ICommand<WarehouseRouteDto>;

internal sealed class CreateWarehouseRouteCommandValidator : AbstractValidator<CreateWarehouseRouteCommand>
{
    public CreateWarehouseRouteCommandValidator() => RuleFor(c => c.Request).SetValidator(new WarehouseRouteCreateValidator());
}

internal sealed record ChangeWarehouseRouteCommand(short From, short To, WarehouseRouteChange Request, uint? Version) : ICommand<WarehouseRouteDto>;

internal sealed class ChangeWarehouseRouteCommandValidator : AbstractValidator<ChangeWarehouseRouteCommand>
{
    public ChangeWarehouseRouteCommandValidator() => RuleFor(c => c.Request).SetValidator(new WarehouseRouteChangeValidator());
}

internal sealed record SetWarehouseRouteArchivedCommand(short From, short To, bool Archived, uint? Version) : ICommand<WarehouseRouteDto>;

/// <summary>
/// The routes of the warehouse network (STAGE_7_PLAN 3.1 and 12.2, PR 7j2b). The pair is fixed; a route between archived
/// warehouses cannot be created (SS500); while an open transfer runs between the same pair in the route's direction, the
/// route can be neither changed nor archived (SS501). <c>trg_warehouse_route_guard</c> repeats every rule in the database.
/// </summary>
internal sealed class WarehouseRouteHandler(InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork, ICurrentUser user, TimeProvider clock)
    : IQueryHandler<ListWarehouseRoutesQuery, IReadOnlyList<WarehouseRouteDto>>,
      IQueryHandler<ListTransferRoutesQuery, IReadOnlyList<TransferRouteOption>>,
      ICommandHandler<CreateWarehouseRouteCommand, WarehouseRouteDto>,
      ICommandHandler<ChangeWarehouseRouteCommand, WarehouseRouteDto>,
      ICommandHandler<SetWarehouseRouteArchivedCommand, WarehouseRouteDto>
{
    private static readonly TransferStatus[] Open = [TransferStatus.Proposed, TransferStatus.Approved, TransferStatus.Dispatched];

    public async Task<Result<IReadOnlyList<WarehouseRouteDto>>> Handle(ListWarehouseRoutesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<Warehouse>().AsNoTracking().AnyAsync(w => w.Id == query.WarehouseId, cancellationToken).ConfigureAwait(false))
        {
            return RouteErrors.WarehouseNotFound;
        }

        var routes = await Dtos(r => r.FromWarehouseId == query.WarehouseId || r.ToWarehouseId == query.WarehouseId)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return routes.OrderBy(r => r.FromWarehouseId != query.WarehouseId).ThenBy(r => r.FromCode, StringComparer.Ordinal)
            .ThenBy(r => r.ToCode, StringComparer.Ordinal).ToList();
    }

    public async Task<Result<WarehouseRouteDto>> Handle(CreateWarehouseRouteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        var ends = await db.Set<Warehouse>().AsNoTracking().Where(w => w.Id == request.FromWarehouseId || w.Id == request.ToWarehouseId)
            .Select(w => w.IsArchived).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (ends.Count != 2)
        {
            return RouteErrors.WarehouseNotFound;
        }

        if (ends.Contains(true))
        {
            return CatalogErrors.Archived("warehouse");
        }

        if (await db.Set<WarehouseRoute>().AsNoTracking()
                .AnyAsync(r => r.FromWarehouseId == request.FromWarehouseId && r.ToWarehouseId == request.ToWarehouseId, cancellationToken).ConfigureAwait(false))
        {
            return RouteErrors.Exists;
        }

        var created = WarehouseRoute.Create(request.FromWarehouseId, request.ToWarehouseId,
            new RouteTerms(request.DistanceKm, request.TransitHours, request.TransportCostEur));
        if (created.IsFailure)
        {
            return created.Error;
        }

        db.Add(created.Value);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(request.FromWarehouseId, request.ToWarehouseId, cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<WarehouseRouteDto>> Handle(ChangeWarehouseRouteCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.From, command.To, command.Version, route =>
        {
            var request = command.Request;
            var changed = route.Change(new RouteTerms(request.DistanceKm, request.TransitHours, request.TransportCostEur));
            return changed.IsFailure ? changed.Error : (Result<bool>)changed.Value;
        }, cancellationToken);
    }

    public Task<Result<WarehouseRouteDto>> Handle(SetWarehouseRouteArchivedCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return ChangeAsync(command.From, command.To, command.Version, route =>
        {
            var before = route.IsArchived;
            if (command.Archived)
            {
                route.Archive(clock.GetUtcNow(), user.UserId);
            }
            else
            {
                route.Restore();
            }

            return before != route.IsArchived;
        }, cancellationToken);
    }

    /// <summary>
    /// The pickers offer only what the server accepts (owner, 30 November 2026): a route that is not archived, between two
    /// warehouses that are not archived, as <c>CreateTransfer</c> and its triggers require.
    /// </summary>
    public async Task<Result<IReadOnlyList<TransferRouteOption>>> Handle(ListTransferRoutesQuery query, CancellationToken cancellationToken) =>
        await (from r in db.Set<WarehouseRoute>().AsNoTracking()
               join f in db.Set<Warehouse>() on r.FromWarehouseId equals f.Id
               join t in db.Set<Warehouse>() on r.ToWarehouseId equals t.Id
               where !r.IsArchived && !f.IsArchived && !t.IsArchived
               orderby f.Code, t.Code
               select new TransferRouteOption(r.FromWarehouseId, f.Code, f.Name, r.ToWarehouseId, t.Code, t.Name, r.TransitHours))
            .ToListAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Open transfers between the pair in this direction; the trigger counts the same.</summary>
    /// <summary>Open transfers per (from, to) pair, for the CSV import's check.</summary>
    internal static async Task<Dictionary<(short From, short To), int>> OpenTransfersByPairAsync(InventoryDbContext db, CancellationToken cancellationToken) =>
        (await db.Set<TransferOrder>().AsNoTracking().Where(t => Open.Contains(t.Status))
            .GroupBy(t => new { t.FromWarehouseId, t.ToWarehouseId }).Select(g => new { g.Key.FromWarehouseId, g.Key.ToWarehouseId, Count = g.Count() })
            .ToListAsync(cancellationToken).ConfigureAwait(false))
        .ToDictionary(x => (x.FromWarehouseId, x.ToWarehouseId), x => x.Count);

    internal static Task<int> OpenTransfersAsync(InventoryDbContext db, short from, short to, CancellationToken cancellationToken) =>
        db.Set<TransferOrder>().AsNoTracking().CountAsync(t => t.FromWarehouseId == from && t.ToWarehouseId == to && Open.Contains(t.Status), cancellationToken);

    private async Task<Result<WarehouseRouteDto>> ChangeAsync(
        short from, short to, uint? version, Func<WarehouseRoute, Result<bool>> change, CancellationToken cancellationToken)
    {
        if (version is null)
        {
            return CatalogErrors.VersionRequired;
        }

        var route = await db.Set<WarehouseRoute>().SingleOrDefaultAsync(r => r.FromWarehouseId == from && r.ToWarehouseId == to, cancellationToken)
            .ConfigureAwait(false);
        if (route is null)
        {
            return RouteErrors.NotFound;
        }

        db.Entry(route).Property<uint>("xmin").OriginalValue = version.Value;
        var changed = change(route);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        if (changed.Value && await OpenTransfersAsync(db, from, to, cancellationToken).ConfigureAwait(false) is > 0 and var open)
        {
            return RouteErrors.InUse(open);
        }

        db.Entry(route).Property(r => r.UpdatedAt).IsModified = true;   // checks If-Match and gives a new version even if nothing changed
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await DtoAsync(from, to, cancellationToken).ConfigureAwait(false);
    }

    private async Task<WarehouseRouteDto> DtoAsync(short from, short to, CancellationToken cancellationToken) =>
        await Dtos(r => r.FromWarehouseId == from && r.ToWarehouseId == to).SingleAsync(cancellationToken).ConfigureAwait(false);

    private IQueryable<WarehouseRouteDto> Dtos(System.Linq.Expressions.Expression<Func<WarehouseRoute, bool>> filter) =>
        from r in db.Set<WarehouseRoute>().AsNoTracking().Where(filter)
        join f in db.Set<Warehouse>() on r.FromWarehouseId equals f.Id
        join t in db.Set<Warehouse>() on r.ToWarehouseId equals t.Id
        select new WarehouseRouteDto(r.FromWarehouseId, f.Code, r.ToWarehouseId, t.Code, r.DistanceKm, r.TransitHours, r.TransportCostEur, r.IsArchived,
            db.Set<TransferOrder>().Count(o => o.FromWarehouseId == r.FromWarehouseId && o.ToWarehouseId == r.ToWarehouseId && Open.Contains(o.Status)),
            Versions.Format(EF.Property<uint>(r, "xmin")));
}

/// <summary>The route endpoints under <c>/api/v1/inventory</c> (PR 7j2b).</summary>
internal static class WarehouseRouteEndpoints
{
    private static readonly WarehouseRouteDto Example = new(1, "VLN", 3, "KLP", 311m, 5.5m, 145m, false, 0, "9012");

    private const string Rules =
        " The pair never changes. A route needs two active warehouses (422 SS500 otherwise). While an open transfer (proposed, approved, dispatched) "
        + "runs between the same pair in the route's direction, the route can be neither changed nor archived (409 SS501); the database refuses the same. "
        + "An archived route gets no new transfers (422 SS500). Permission Inventory.Warehouse.Edit for writes.";

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/warehouses/{id:long}/routes", async (
                [Description("Warehouse id.")] long id, IQueryHandler<ListWarehouseRoutesQuery, IReadOnlyList<WarehouseRouteDto>> handler, CancellationToken cancellationToken) =>
                id is < 1 or > short.MaxValue
                    ? RouteErrors.WarehouseNotFound.ToProblem()
                    : (await handler.Handle(new ListWarehouseRoutesQuery((short)id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Warehouse.View)
            .WithTags("Warehouses")
            .WithName("ListWarehouseRoutes")
            .WithSummary("Lists the routes from and to a warehouse.")
            .WithDescription("The routes leaving the warehouse first, then those arriving, each with its open transfers. Permission Inventory.Warehouse.View." + Rules)
            .Produces<IReadOnlyList<WarehouseRouteDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example });

        v1.MapGet("/warehouse-routes/lookup", async (IQueryHandler<ListTransferRoutesQuery, IReadOnlyList<TransferRouteOption>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListTransferRoutesQuery(), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Warehouse.View)
            .WithTags("Warehouses")
            .WithName("LookupTransferRoutes")
            .WithSummary("Lists the routes a new transfer may use.")
            .WithDescription(
                "The pickers of the transfer form (STAGE_7_PLAN 4.1): every route that is not archived between two warehouses that are not "
                + "archived, ordered by the source and destination codes. A route to or from an archived warehouse is left out even if the "
                + "route itself is active, because POST /transfers refuses it (422 SS500). Permission Inventory.Warehouse.View.")
            .Produces<IReadOnlyList<TransferRouteOption>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .WithResponseExample(StatusCodes.Status200OK, new[] { new TransferRouteOption(1, "VLN", "Vilnius central hub", 3, "KLP", "Klaipeda hub", 5.5m) });

        v1.MapPost("/warehouse-routes", async (WarehouseRouteCreate request, ICommandHandler<CreateWarehouseRouteCommand, WarehouseRouteDto> handler, CancellationToken cancellationToken) =>
            {
                var result = await handler.Handle(new CreateWarehouseRouteCommand(request), cancellationToken).ConfigureAwait(false);
                return result.IsSuccess
                    ? Results.Created($"/api/v1/inventory/warehouse-routes/{result.Value.FromWarehouseId}/{result.Value.ToWarehouseId}", result.Value)
                    : result.Error.ToProblem();
            })
            .RequireAuthorization(Permissions.Inventory.Warehouse.Edit)
            .WithTags("Warehouses")
            .WithName("CreateWarehouseRoute")
            .WithSummary("Adds a transport route.")
            .WithDescription("One direction; the way back is a route of its own. A second route for the same pair and direction is 409 Inventory.RouteExists." + Rules)
            .Accepts<WarehouseRouteCreate>("application/json")
            .Produces<WarehouseRouteDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new WarehouseRouteCreate(1, 3, 311m, 5.5m, 145m))
            .WithResponseExample(StatusCodes.Status201Created, Example)
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(RouteErrors.Exists))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(CatalogErrors.Archived("warehouse")));

        v1.MapPut("/warehouse-routes/{from:int}/{to:int}", async (
                [Description("Warehouse the route leaves from.")] short from, [Description("Warehouse the route goes to.")] short to, WarehouseRouteChange request,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<ChangeWarehouseRouteCommand, WarehouseRouteDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ChangeWarehouseRouteCommand(from, to, request, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Warehouse.Edit)
            .WithTags("Warehouses")
            .WithName("ChangeWarehouseRoute")
            .WithSummary("Changes a route's distance, transit time and cost.")
            .WithDescription("Needs If-Match (missing: 400 Catalog.VersionRequired; stale: 409)." + Rules)
            .Accepts<WarehouseRouteChange>("application/json")
            .Produces<WarehouseRouteDto>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithRequestExample(new WarehouseRouteChange(311m, 6m, 150m))
            .WithResponseExample(StatusCodes.Status200OK, Example)
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(RouteErrors.InUse(2)));

        MapState(v1, "archive", archived: true, "ArchiveWarehouseRoute", "Archives a route.");
        MapState(v1, "restore", archived: false, "RestoreWarehouseRoute", "Restores an archived route.");
    }

    private static void MapState(IEndpointRouteBuilder v1, string action, bool archived, string name, string summary) =>
        v1.MapPost($"/warehouse-routes/{{from:int}}/{{to:int}}/{action}", async (
                [Description("Warehouse the route leaves from.")] short from, [Description("Warehouse the route goes to.")] short to,
                [Description("The version read, as its ETag.")][FromHeader(Name = "If-Match")] string? ifMatch,
                ICommandHandler<SetWarehouseRouteArchivedCommand, WarehouseRouteDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new SetWarehouseRouteArchivedCommand(from, to, archived, Versions.Parse(ifMatch)), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Inventory.Warehouse.Edit)
            .WithTags("Warehouses")
            .WithName(name)
            .WithSummary(summary)
            .WithDescription("Needs If-Match. An archived route stays on transfers and history." + Rules)
            .Produces<WarehouseRouteDto>()
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status409Conflict)
            .WithResponseExample(StatusCodes.Status200OK, Example with { IsArchived = archived })
            .WithResponseExample(StatusCodes.Status409Conflict, OpenApiConventions.Problem(RouteErrors.InUse(1)));
}
