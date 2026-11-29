using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Identity.Domain.Organisation;

/// <summary>
/// The rights rules of positions and roles (ADR 0028), as pure decisions over facts the handlers gather (PR 7k4b,
/// STAGE_7_PLAN 12.3). Each method returns the first rule a change breaks, in the order the API has always answered, or
/// <see langword="null"/>. The database repeats the rules that protect rights (SS301 triggers, #232); the golden access
/// matrix pins the behaviour.
/// </summary>
internal static class OrganisationPolicy
{
    /// <summary>Changing a position's role template: never a locked position or one's own, never a conflict of duties, never the last administrator.</summary>
    public static Error? PositionChange(PositionChangeFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.IsLocked)
        {
            return RoleErrors.PositionLocked;
        }

        if (facts.IsOwnPosition)
        {
            return RoleErrors.OwnPosition;
        }

        if (facts.DutyConflict is { } pair)
        {
            return RoleErrors.DutyConflict(pair);
        }

        return LosesLastAdministrator(facts.WasAdministrator, facts.StaysAdministrator, facts.AnotherAdministratorExists)
            ? OrganisationErrors.LastAdministrator
            : null;
    }

    /// <summary>Archiving a position: never a locked one, never one an active employee holds.</summary>
    public static Error? PositionArchive(bool isLocked, bool heldByActiveEmployee)
    {
        if (isLocked)
        {
            return RoleErrors.PositionLocked;
        }

        return heldByActiveEmployee ? OrganisationErrors.PositionInUse : null;
    }

    /// <summary>Changing a role's permissions: never a locked role or one the user holds, never a conflict of duties.</summary>
    public static Error? RoleChange(bool isLocked, bool heldByUser, (string First, string Second)? dutyConflict)
    {
        if (isLocked)
        {
            return RoleErrors.Locked;
        }

        if (heldByUser)
        {
            return RoleErrors.OwnRole;
        }

        return dutyConflict is { } pair ? RoleErrors.DutyConflict(pair) : null;
    }

    /// <summary>Archiving a role: never one a position's role template holds.</summary>
    public static Error? RoleArchive(bool heldByPosition) => heldByPosition ? RoleErrors.InUse : null;

    /// <summary>Copying a role: never the Superadministrator role, whose rights are not handed on.</summary>
    public static Error? RoleCopy(string sourceCode) =>
        string.Equals(sourceCode, ApiContracts.Authorization.AppRoles.Superadministrator, StringComparison.Ordinal) ? RoleErrors.SuperadministratorRole : null;

    // ---- Employees and accounts (part 2, STAGE_7_PLAN 12.3) -----------------------------------------------------

    /// <summary>A position an employee is put into: it must exist and not be archived (<see langword="null"/> = not found).</summary>
    public static Error? PositionAvailable(bool? isArchived) => isArchived switch
    {
        null => OrganisationErrors.PositionNotFound,
        true => OrganisationErrors.PositionArchived,
        _ => null,
    };

    /// <summary>
    /// Hiring into a position: it must be available, and only a superadministrator hires into the Superadministrator
    /// position (ADR 0028).
    /// </summary>
    public static Error? EmployeeHire(bool? positionArchived, bool intoSuperadministratorPosition, bool actorIsSuperadministrator) =>
        PositionAvailable(positionArchived)
        ?? (intoSuperadministratorPosition && !actorIsSuperadministrator ? RoleErrors.SuperadministratorOnly : null);

    /// <summary>A new employee's code and e-mail are unique (the code first, as the API has always answered).</summary>
    public static Error? EmployeeUnique(bool codeTaken, bool emailTaken)
    {
        if (codeTaken)
        {
            return OrganisationErrors.CodeTaken;
        }

        return emailTaken ? OrganisationErrors.EmailTaken : null;
    }

    /// <summary>
    /// Moving an employee to another position: never one's own employee (someone else grants rights), only into an
    /// available position, only a superadministrator moves someone into or out of the Superadministrator position, the
    /// last active superadministrator stays, and so does the last administrator (ADR 0028).
    /// </summary>
    public static Error? EmployeeMove(EmployeeMoveFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.IsOwnAccount)
        {
            return RoleErrors.OwnPosition;
        }

        if (PositionAvailable(facts.TargetPositionArchived) is { } unavailable)
        {
            return unavailable;
        }

        if ((facts.LeavesSuperadministratorPosition || facts.EntersSuperadministratorPosition) && !facts.ActorIsSuperadministrator)
        {
            return RoleErrors.SuperadministratorOnly;
        }

        if (facts.LeavesSuperadministratorPosition && facts.LosesLastSuperadministrator)
        {
            return RoleErrors.LastSuperadministrator;
        }

        return facts.LosesLastAdministrator ? OrganisationErrors.LastAdministrator : null;
    }

    /// <summary>An employee leaving: never oneself, never the last administrator or the last superadministrator.</summary>
    public static Error? EmployeeLeave(bool isOwnAccount, bool losesLastAdministrator, bool losesLastSuperadministrator)
    {
        if (isOwnAccount)
        {
            return UserErrors.OwnAdministration;
        }

        return LastHolder(losesLastAdministrator, losesLastSuperadministrator);
    }

    /// <summary>Erasing an employee's personal data: once only, never the last administrator or superadministrator.</summary>
    public static Error? EmployeeAnonymise(bool alreadyAnonymised, bool losesLastAdministrator, bool losesLastSuperadministrator) =>
        alreadyAnonymised ? OrganisationErrors.EmployeeAnonymised : LastHolder(losesLastAdministrator, losesLastSuperadministrator);

    /// <summary>An account is opened for an active employee who has none yet.</summary>
    public static Error? AccountOpen(bool employeeActive, bool hasAccount)
    {
        if (!employeeActive)
        {
            return OrganisationErrors.EmployeeInactive;
        }

        return hasAccount ? OrganisationErrors.AccountExists : null;
    }

    /// <summary>Deactivating an account: never one's own, never the last superadministrator's.</summary>
    public static Error? AccountDeactivate(bool isOwnAccount, bool losesLastSuperadministrator)
    {
        if (isOwnAccount)
        {
            return UserErrors.OwnAdministration;
        }

        return losesLastSuperadministrator ? RoleErrors.LastSuperadministrator : null;
    }

    /// <summary>An anonymised account or employee is never changed again.</summary>
    public static Error? AccountChange(bool anonymised) => anonymised ? UserErrors.Anonymised : null;

    /// <summary>The last administrator first, then the last superadministrator, as the API has always answered.</summary>
    private static Error? LastHolder(bool losesLastAdministrator, bool losesLastSuperadministrator)
    {
        if (losesLastAdministrator)
        {
            return OrganisationErrors.LastAdministrator;
        }

        return losesLastSuperadministrator ? RoleErrors.LastSuperadministrator : null;
    }

    /// <summary>Whether a change takes away the administrator rights nobody else would keep.</summary>
    public static bool LosesLastAdministrator(bool wasAdministrator, bool staysAdministrator, bool anotherAdministratorExists) =>
        wasAdministrator && !staysAdministrator && !anotherAdministratorExists;
}

/// <summary>What a position change depends on, gathered by the handler.</summary>
internal sealed record PositionChangeFacts(
    bool IsLocked, bool IsOwnPosition, (string First, string Second)? DutyConflict, bool WasAdministrator, bool StaysAdministrator, bool AnotherAdministratorExists);

/// <summary>What moving an employee to another position depends on, gathered by the handler.</summary>
internal sealed record EmployeeMoveFacts(
    bool IsOwnAccount,
    bool? TargetPositionArchived,
    bool LeavesSuperadministratorPosition,
    bool EntersSuperadministratorPosition,
    bool ActorIsSuperadministrator,
    bool LosesLastSuperadministrator,
    bool LosesLastAdministrator);
