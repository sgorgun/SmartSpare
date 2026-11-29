using System.ComponentModel;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence.Configurations;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Procurement.Features.SupplierResponsibles;

internal static class SupplierResponsibleErrors
{
    public static readonly Error SupplierNotFound = Error.NotFound("Procurement.SupplierNotFound", "The supplier does not exist.");

    public static readonly Error UnknownEmployee = Error.BusinessRule("Procurement.UnknownEmployee", "Every responsible must be an active employee.");
}

internal sealed record ListSupplierResponsiblesQuery(int SupplierId) : IQuery<IReadOnlyList<ResponsibleDto>>;

internal sealed record ReplaceSupplierResponsiblesCommand(int SupplierId, ResponsiblesRequest Request) : ICommand<IReadOnlyList<ResponsibleDto>>;

internal sealed class ReplaceSupplierResponsiblesCommandValidator : AbstractValidator<ReplaceSupplierResponsiblesCommand>
{
    public ReplaceSupplierResponsiblesCommandValidator() => RuleFor(c => c.Request).SetValidator(new ResponsiblesRequestValidator());
}

/// <summary>
/// The responsible employees of a supplier (STAGE_7_PLAN 3.7, PR 7k4a): buyers and account managers. No role grants rights,
/// so the change is guarded by <c>Procurement.Supplier.Edit</c>, which the database checks too; employees come from
/// Procurement's employee copy (ADR 0029 amendment 2). An archived supplier gets no new responsibles (SS500); clearing them
/// stays possible.
/// </summary>
internal sealed class SupplierResponsibleHandler(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, ICurrentUser user)
    : IQueryHandler<ListSupplierResponsiblesQuery, IReadOnlyList<ResponsibleDto>>,
      ICommandHandler<ReplaceSupplierResponsiblesCommand, IReadOnlyList<ResponsibleDto>>
{
    public async Task<Result<IReadOnlyList<ResponsibleDto>>> Handle(ListSupplierResponsiblesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!await db.Set<Supplier>().AsNoTracking().AnyAsync(s => s.Id == query.SupplierId, cancellationToken).ConfigureAwait(false))
        {
            return SupplierResponsibleErrors.SupplierNotFound;
        }

        return await ReadAsync(query.SupplierId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<Result<IReadOnlyList<ResponsibleDto>>> Handle(ReplaceSupplierResponsiblesCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var archived = await db.Set<Supplier>().AsNoTracking().Where(s => s.Id == command.SupplierId).Select(s => (bool?)s.IsArchived)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (archived is null)
        {
            return SupplierResponsibleErrors.SupplierNotFound;
        }

        if (archived.Value && command.Request.Responsibles.Count > 0)
        {
            return CatalogErrors.Archived("supplier");
        }

        var roles = (await db.Set<RefAssignmentRole>().AsNoTracking().Where(r => r.RecordKind == SupplierResponsible.RecordKind).Select(r => r.Code)
            .ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet(StringComparer.Ordinal);
        var current = await db.Set<SupplierResponsible>().Where(r => r.SupplierId == command.SupplierId).ToListAsync(cancellationToken).ConfigureAwait(false);
        var change = SupplierResponsibleRules.Replace(
            [.. current.Select(r => new SupplierAssignment(r.EmployeeId, r.Role))], command.Request.Responsibles.Select(e => new SupplierAssignment(e.EmployeeId, e.Role)), roles);
        if (change.IsFailure)
        {
            return change.Error;
        }

        var (added, removed) = change.Value;
        var newEmployees = added.Select(a => a.EmployeeId).Distinct().ToList();
        if (newEmployees.Count > 0)
        {
            var active = await db.Set<EmployeeSnapshot>().AsNoTracking().Where(e => newEmployees.Contains(e.EmployeeId) && e.IsActive).CountAsync(cancellationToken).ConfigureAwait(false);
            if (active != newEmployees.Count)
            {
                return SupplierResponsibleErrors.UnknownEmployee;
            }
        }

        db.RemoveRange(current.Where(r => removed.Contains(new SupplierAssignment(r.EmployeeId, r.Role))));
        db.AddRange(added.Select(a => new SupplierResponsible(command.SupplierId, a.EmployeeId, a.Role, user.UserId)));
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return await ReadAsync(command.SupplierId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<List<ResponsibleDto>> ReadAsync(int supplierId, CancellationToken cancellationToken) =>
        await (from r in db.Set<SupplierResponsible>().AsNoTracking().Where(r => r.SupplierId == supplierId)
               join role in db.Set<RefAssignmentRole>() on new { Kind = SupplierResponsible.RecordKind, Code = r.Role } equals new { Kind = role.RecordKind, role.Code }
               join e in db.Set<EmployeeSnapshot>() on r.EmployeeId equals e.EmployeeId into employees
               from e in employees.DefaultIfEmpty()
               orderby role.Code, e.DisplayName
               select new ResponsibleDto(r.EmployeeId, e == null ? string.Empty : e.Code, e == null ? string.Empty : e.DisplayName, e != null && e.IsActive, r.Role, role.Name, false))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
}

/// <summary>The responsible endpoints of suppliers under <c>/api/v1/procurement</c> (PR 7k4a).</summary>
internal static class SupplierResponsibleEndpoints
{
    private static readonly ResponsibleDto Example = new(Guid.Parse("00000000-0000-4000-8000-000000000012"), "E0012", "Rasa Kazlauskienė", true, "BUYER", "Buyer", false);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/suppliers/{id:int}/responsibles", async (
                [Description("Supplier id.")] int id, IQueryHandler<ListSupplierResponsiblesQuery, IReadOnlyList<ResponsibleDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ListSupplierResponsiblesQuery(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName("ListSupplierResponsibles")
            .WithSummary("Lists the responsible employees of a supplier.")
            .WithDescription("Buyers and account managers; no supplier role grants rights. Permission Procurement.Supplier.View.")
            .Produces<IReadOnlyList<ResponsibleDto>>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example });

        v1.MapPut("/suppliers/{id:int}/responsibles", async (
                [Description("Supplier id.")] int id, ResponsiblesRequest request,
                ICommandHandler<ReplaceSupplierResponsiblesCommand, IReadOnlyList<ResponsibleDto>> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new ReplaceSupplierResponsiblesCommand(id, request), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .WithTags("Suppliers")
            .WithName("ReplaceSupplierResponsibles")
            .WithSummary("Replaces the responsible employees of a supplier.")
            .WithDescription("The list is the whole new set: pairs not in it are removed. Each employee must be active (422 Procurement.UnknownEmployee) and each "
                + "role a supplier role (400 Procurement.UnknownRole); an archived supplier gets no new responsibles (422 SS500). Permission "
                + "Procurement.Supplier.Edit (default: the Administrator), also checked by the database (SS301).")
            .Accepts<ResponsiblesRequest>("application/json")
            .Produces<IReadOnlyList<ResponsibleDto>>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithRequestExample(new ResponsiblesRequest([new ResponsibleEntry(Example.EmployeeId, "BUYER")]))
            .WithResponseExample(StatusCodes.Status200OK, new[] { Example })
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(SupplierResponsibleErrors.UnknownEmployee));
    }
}
