using FluentValidation;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Identity;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Identity.Domain;
using SmartSpare.Modules.Identity.Domain.Organisation;
using SmartSpare.Modules.Identity.Features.Users;
using SmartSpare.Modules.Identity.Infrastructure.Identity;
using SmartSpare.Modules.Identity.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using SmartSpare.Modules.Identity.Infrastructure.Monitoring;

namespace SmartSpare.Modules.Identity.Features.Organisation;

internal sealed record ListEmployeesQuery(string? Search, short? PositionId, bool Archived, int Page, int PageSize) : IQuery<PagedResponse<EmployeeSummary>>;

internal sealed class ListEmployeesQueryValidator : AbstractValidator<ListEmployeesQuery>
{
    public ListEmployeesQueryValidator()
    {
        RuleFor(q => q.Search).MaximumLength(50);
        RuleFor(q => q.Page).GreaterThanOrEqualTo(1);
        RuleFor(q => q.PageSize).InclusiveBetween(1, UserLimits.MaxPageSize);
    }
}

internal sealed record GetEmployeeQuery(Guid Id) : IQuery<EmployeeSummary>;

internal sealed record CreateEmployeeCommand(CreateEmployeeRequest Request) : ICommand<EmployeeSummary>;

internal sealed class CreateEmployeeCommandValidator : AbstractValidator<CreateEmployeeCommand>
{
    public CreateEmployeeCommandValidator() => RuleFor(c => c.Request).SetValidator(new CreateEmployeeRequestValidator());
}

internal sealed record UpdateEmployeeCommand(Guid Id, UpdateEmployeeRequest Request, uint? Version) : ICommand<EmployeeSummary>;

internal sealed class UpdateEmployeeCommandValidator : AbstractValidator<UpdateEmployeeCommand>
{
    public UpdateEmployeeCommandValidator() => RuleFor(c => c.Request).SetValidator(new UpdateEmployeeRequestValidator());
}

internal sealed record ArchiveEmployeeCommand(Guid Id, ArchiveEmployeeRequest Request, uint? Version) : ICommand<EmployeeSummary>;

internal sealed record RestoreEmployeeCommand(Guid Id, uint? Version) : ICommand<EmployeeSummary>;

internal sealed record CreateAccountCommand(Guid EmployeeId, CreateAccountRequest Request) : ICommand<EmployeeSummary>;

internal sealed class CreateAccountCommandValidator : AbstractValidator<CreateAccountCommand>
{
    public CreateAccountCommandValidator() => RuleFor(c => c.Request).SetValidator(new CreateAccountRequestValidator());
}

internal sealed record AnonymiseEmployeeCommand(Guid Id) : ICommand<EmployeeSummary>;

/// <summary>
/// Employees: the single source of who is who (ADR 0026). A new position or leaving the company rotates the stamp of
/// the employee's account, so the new roles, or the end of every session, apply at the next session check; sign-in is
/// refused at once for an employee who left. Written as <c>app_admin</c> for the transaction only.
/// </summary>
internal sealed class EmployeeAdministration(
    IdentityDbContext db, IUnitOfWork<IdentityDbContext> unitOfWork, AdminSession admin, AdministratorGuard administrators, IdentityFunctions functions,
    UserManager<AppUser> users, IPasswordHasher<AppUser> hasher, ICurrentUser currentUser, TimeProvider clock,
    RightsGuard guard, IQueryHandler<GetEmployeeQuery, EmployeeSummary> reader, IdentityMetrics metrics)
    : ICommandHandler<CreateEmployeeCommand, EmployeeSummary>,
      ICommandHandler<UpdateEmployeeCommand, EmployeeSummary>,
      ICommandHandler<ArchiveEmployeeCommand, EmployeeSummary>,
      ICommandHandler<RestoreEmployeeCommand, EmployeeSummary>,
      ICommandHandler<CreateAccountCommand, EmployeeSummary>,
      ICommandHandler<AnonymiseEmployeeCommand, EmployeeSummary>
{
    public async Task<Result<EmployeeSummary>> Handle(CreateEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var request = command.Request;
        if (OrganisationPolicy.EmployeeHire(
                await PositionArchivedAsync(request.PositionId, cancellationToken).ConfigureAwait(false),
                await guard.IsSuperadministratorPositionAsync(request.PositionId, cancellationToken).ConfigureAwait(false),
                guard.HoldsRole(AppRoles.Superadministrator)) is { } refused)
        {
            return refused;
        }

        var created = Employee.Create(Guid.NewGuid(), request.Code, new EmployeeDetails(request.FullName, request.Email, request.Phone, request.PositionId, request.HiredOn));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var employee = created.Value;
        if (OrganisationPolicy.EmployeeUnique(
                await db.Set<Employee>().AsNoTracking().AnyAsync(e => e.Code == employee.Code, cancellationToken).ConfigureAwait(false),
                await EmailTakenAsync(employee.Email, null, cancellationToken).ConfigureAwait(false)) is { } duplicate)
        {
            return duplicate;
        }

        await admin.EnterAsync(cancellationToken).ConfigureAwait(false);
        db.Add(employee);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await EmployeeDirectoryPublication.QueueAsync(db, unitOfWork, [employee.Id], cancellationToken).ConfigureAwait(false);
        return await reader.Handle(new GetEmployeeQuery(employee.Id), cancellationToken).ConfigureAwait(false);
    }

    public Task<Result<EmployeeSummary>> Handle(UpdateEmployeeCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.Id, command.Version, "position", async (employee, account) =>
        {
            var request = command.Request;
            if (request.PositionId != employee.PositionId)
            {
                // ADR 0028: the handler gathers the facts and OrganisationPolicy decides: never one's own employee, an
                // available position, the Superadministrator position only by a superadministrator, and the last
                // superadministrator and administrator stay.
                var leavesSuper = await guard.IsSuperadministratorPositionAsync(employee.PositionId, cancellationToken).ConfigureAwait(false);
                var move = new EmployeeMoveFacts(
                    IsOwnAccount: account is not null && account.Id == currentUser.UserId,
                    TargetPositionArchived: await PositionArchivedAsync(request.PositionId, cancellationToken).ConfigureAwait(false),
                    LeavesSuperadministratorPosition: leavesSuper,
                    EntersSuperadministratorPosition: await guard.IsSuperadministratorPositionAsync(request.PositionId, cancellationToken).ConfigureAwait(false),
                    ActorIsSuperadministrator: guard.HoldsRole(AppRoles.Superadministrator),
                    LosesLastSuperadministrator: leavesSuper && await guard.LosesLastSuperadministratorAsync(employee.Id, cancellationToken).ConfigureAwait(false),
                    LosesLastAdministrator: await LosesLastAdministratorAsync(employee, cancellationToken).ConfigureAwait(false));
                if (OrganisationPolicy.EmployeeMove(move) is { } refused)
                {
                    return refused;
                }
            }

            var email = string.IsNullOrWhiteSpace(request.Email) ? null : EmailAddress.Create(request.Email.Trim());
            if (email is { IsSuccess: true } && await EmailTakenAsync(email.Value, employee.Id, cancellationToken).ConfigureAwait(false))
            {
                return OrganisationErrors.EmailTaken;
            }

            var changed = employee.Update(new EmployeeDetails(request.FullName, request.Email, request.Phone, request.PositionId, request.HiredOn));
            if (changed.IsFailure)
            {
                return changed.Error;
            }

            if (changed.Value)
            {
                account?.RotateSecurityStamp();
            }

            return Result.Success();
        }, cancellationToken);

    public Task<Result<EmployeeSummary>> Handle(ArchiveEmployeeCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.Id, command.Version, "leaving", async (employee, account) =>
        {
            if (OrganisationPolicy.EmployeeLeave(
                    account?.Id == currentUser.UserId,
                    await LosesLastAdministratorAsync(employee, cancellationToken).ConfigureAwait(false),
                    await guard.LosesLastSuperadministratorAsync(employee.Id, cancellationToken).ConfigureAwait(false)) is { } refused)
            {
                return refused;
            }

            var archived = employee.Archive(command.Request.LeftOn, clock.GetUtcNow(), currentUser.UserId);
            if (archived.IsSuccess)
            {
                account?.RotateSecurityStamp();
            }

            return archived;
        }, cancellationToken);

    public Task<Result<EmployeeSummary>> Handle(RestoreEmployeeCommand command, CancellationToken cancellationToken) =>
        ChangeAsync(command.Id, command.Version, "restore", async (employee, account) =>
        {
            if (OrganisationPolicy.PositionAvailable(await PositionArchivedAsync(employee.PositionId, cancellationToken).ConfigureAwait(false)) is { } unavailable)
            {
                return unavailable;
            }

            var restored = employee.Restore();
            if (restored.IsSuccess)
            {
                account?.RotateSecurityStamp();
            }

            return restored;
        }, cancellationToken);

    /// <summary>Creates the employee's account; its roles come from the position, the person's data stays on the employee.</summary>
    public async Task<Result<EmployeeSummary>> Handle(CreateAccountCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await db.Set<Employee>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == command.EmployeeId, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            return OrganisationErrors.EmployeeNotFound;
        }

        if (OrganisationPolicy.AccountOpen(
                employee.IsActive,
                await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.EmployeeId == employee.Id, cancellationToken).ConfigureAwait(false)) is { } refused)
        {
            return refused;
        }

        var userName = UserName.Create(command.Request.UserName);
        if (userName.IsFailure)
        {
            return userName.Error;
        }

        if (await db.Set<AppUser>().AsNoTracking().AnyAsync(u => u.UserName == userName.Value, cancellationToken).ConfigureAwait(false))
        {
            return UserErrors.UserNameTaken;
        }

        // A placeholder hash satisfies the format CHECK while the password validators run on the new user.
        var user = AppUser.Create(Guid.NewGuid(), employee.Id, userName.Value, hasher.HashPassword(null!, command.Request.Password));
        if (await PasswordChecks.ValidateAsync(users, user, command.Request.Password).ConfigureAwait(false) is { } rejected)
        {
            return rejected;
        }

        await admin.EnterAsync(cancellationToken).ConfigureAwait(false);
        db.Add(user);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await EmployeeDirectoryPublication.QueueAsync(db, unitOfWork, [employee.Id], cancellationToken).ConfigureAwait(false);
        return await reader.Handle(new GetEmployeeQuery(employee.Id), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>GDPR erasure through <c>iam.anonymise_employee</c>, which refuses the acting administrator (SS301) and repeats the role check.</summary>
    public async Task<Result<EmployeeSummary>> Handle(AnonymiseEmployeeCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var employee = await db.Set<Employee>().AsNoTracking().SingleOrDefaultAsync(e => e.Id == command.Id, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            return OrganisationErrors.EmployeeNotFound;
        }

        var anonymised = employee.AnonymisedAt is not null;
        if (OrganisationPolicy.EmployeeAnonymise(
                anonymised,
                !anonymised && await LosesLastAdministratorAsync(employee, cancellationToken).ConfigureAwait(false),
                !anonymised && await guard.LosesLastSuperadministratorAsync(employee.Id, cancellationToken).ConfigureAwait(false)) is { } refused)
        {
            return refused;
        }

        await admin.EnterAsync(cancellationToken).ConfigureAwait(false);
        await functions.AnonymiseEmployeeAsync(command.Id, cancellationToken).ConfigureAwait(false);
        await EmployeeDirectoryPublication.QueueAsync(db, unitOfWork, [command.Id], cancellationToken).ConfigureAwait(false);
        return await reader.Handle(new GetEmployeeQuery(command.Id), cancellationToken).ConfigureAwait(false);
    }

    private async Task<Result<EmployeeSummary>> ChangeAsync(
        Guid id, uint? version, string rightsCause, Func<Employee, AppUser?, Task<Result>> change, CancellationToken cancellationToken)
    {
        if (version is null)
        {
            return VersionErrors.Required;
        }

        var employee = await db.Set<Employee>().SingleOrDefaultAsync(e => e.Id == id, cancellationToken).ConfigureAwait(false);
        if (employee is null)
        {
            return OrganisationErrors.EmployeeNotFound;
        }

        if (employee.AnonymisedAt is not null)
        {
            return OrganisationErrors.EmployeeAnonymised;
        }

        db.Entry(employee).Property<uint>("xmin").OriginalValue = version.Value;
        var account = await db.Set<AppUser>().SingleOrDefaultAsync(u => u.EmployeeId == id, cancellationToken).ConfigureAwait(false);
        var stamp = account?.SecurityStamp;
        var result = await change(employee, account).ConfigureAwait(false);
        if (result.IsFailure)
        {
            return result.Error;
        }

        await admin.EnterAsync(cancellationToken).ConfigureAwait(false);
        await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        if (account is not null && account.SecurityStamp != stamp)
        {
            metrics.RightsRefreshed(rightsCause);
        }

        await EmployeeDirectoryPublication.QueueAsync(db, unitOfWork, [id], cancellationToken).ConfigureAwait(false);
        return await reader.Handle(new GetEmployeeQuery(id), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Whether the position is archived; <see langword="null"/> when it does not exist.</summary>
    private Task<bool?> PositionArchivedAsync(short positionId, CancellationToken cancellationToken) =>
        db.Set<Position>().AsNoTracking().Where(p => p.Id == positionId).Select(p => (bool?)p.IsArchived)
            .SingleOrDefaultAsync(cancellationToken);

    /// <summary>Whether this employee is an active administrator and no other one would remain.</summary>
    private async Task<bool> LosesLastAdministratorAsync(Employee employee, CancellationToken cancellationToken)
    {
        var template = await db.Set<Position>().AsNoTracking().Where(p => p.Id == employee.PositionId)
            .SelectMany(p => p.Roles.Select(r => r.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        return employee.IsActive
            && await administrators.GrantsAdministratorAsync(template.ToHashSet(), cancellationToken).ConfigureAwait(false)
            && !await administrators.AnotherAdministratorExistsAsync(employee.Id, null, cancellationToken).ConfigureAwait(false);
    }

    private Task<bool> EmailTakenAsync(EmailAddress? email, Guid? except, CancellationToken cancellationToken) =>
        email is null
            ? Task.FromResult(false)
            : db.Set<Employee>().AsNoTracking().AnyAsync(e => e.Email == email && e.Id != except, cancellationToken);
}
