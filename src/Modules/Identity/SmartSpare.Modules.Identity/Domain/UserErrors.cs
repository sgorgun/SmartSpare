using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Identity.Domain;

/// <summary>The refusals of account administration; in the domain so that <see cref="Organisation.OrganisationPolicy"/> can answer with them.</summary>
internal static class UserErrors
{
    public static readonly Error NotFound = Error.NotFound("Identity.UserNotFound", "The user does not exist.");

    public static readonly Error OwnAdministration = Error.BusinessRule(
        "Identity.OwnAdministration", "You cannot deactivate yourself or remove your own Administrator role.");

    public static readonly Error UserNameTaken = Error.Conflict("Identity.UserNameTaken", "This user name or e-mail address is already used.");

    public static readonly Error WrongPassword = Error.Validation("Identity.WrongPassword", "The current password is not correct.");

    public static readonly Error Anonymised = Error.BusinessRule("Identity.Anonymised", "The user was anonymised and cannot be changed.");

    /// <summary>The password validators' messages, joined.</summary>
    public static Error PasswordRejected(IEnumerable<string> descriptions) =>
        Error.Validation("Identity.PasswordRejected", string.Join(" ", descriptions));
}
