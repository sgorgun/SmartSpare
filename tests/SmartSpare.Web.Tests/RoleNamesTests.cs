using System.Globalization;
using System.Resources;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.Web.Client.Resources;

namespace SmartSpare.Web.Tests;

/// <summary>
/// Every role code has a display name, so no screen shows a resource key such as "Role.SUPERADMINISTRATOR" (found by the
/// 7s2 screenshots of the users page, plan 12.1).
/// </summary>
public sealed class RoleNamesTests
{
    [Fact]
    public void Every_role_including_the_superadministrator_has_a_display_name()
    {
        var resources = new ResourceManager(typeof(SharedResource));
        string[] roles = [.. AppRoles.All, AppRoles.Superadministrator];

        roles.Where(r => string.IsNullOrWhiteSpace(resources.GetString("Role." + r, CultureInfo.InvariantCulture)))
            .ShouldBeEmpty("each role code needs a Role.<code> entry in SharedResource.resx");
    }
}
