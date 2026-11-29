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

    /// <summary>Whether a change takes away the administrator rights nobody else would keep.</summary>
    public static bool LosesLastAdministrator(bool wasAdministrator, bool staysAdministrator, bool anotherAdministratorExists) =>
        wasAdministrator && !staysAdministrator && !anotherAdministratorExists;
}

/// <summary>What a position change depends on, gathered by the handler.</summary>
internal sealed record PositionChangeFacts(
    bool IsLocked, bool IsOwnPosition, (string First, string Second)? DutyConflict, bool WasAdministrator, bool StaysAdministrator, bool AnotherAdministratorExists);
