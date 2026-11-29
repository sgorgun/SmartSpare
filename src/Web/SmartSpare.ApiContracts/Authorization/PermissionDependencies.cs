namespace SmartSpare.ApiContracts.Authorization;

/// <summary>
/// Permissions that only work together with others (#232). The database checks every catalogue write with the
/// catalogue's own permissions, so an import that writes a catalogue also needs that catalogue's create and edit
/// permissions. The roles screen warns when a role is saved with an entry but without what it needs; nothing is granted
/// automatically.
/// </summary>
public static class PermissionDependencies
{
    /// <summary>For each permission, the permissions it needs to work.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyList<string>> Needs { get; } = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
    {
        // A parts import inserts and updates catalog.part as the importing user.
        [Permissions.Inventory.Import.Run] = [Permissions.Inventory.Part.Create, Permissions.Inventory.Part.Edit],

        // A customer's name is personal data: whoever writes a customer must see the real name, or a masked one would be
        // saved over it (plan 14.5). The API and the database refuse such a write.
        [Permissions.Fleet.Customer.Create] = [Permissions.Fleet.Customer.ViewPersonalData],
        [Permissions.Fleet.Customer.Edit] = [Permissions.Fleet.Customer.ViewPersonalData],

        // Editing supplier contact persons (personal data) needs the permission to see them unmasked (plan 14.7).
        [Permissions.Procurement.Supplier.Edit] = [Permissions.Procurement.Supplier.ViewPersonalData],
    };

    /// <summary>The permissions of <paramref name="held"/> that lack something they need, each with what is missing.</summary>
    public static IReadOnlyList<PermissionGap> Gaps(IEnumerable<string> held)
    {
        ArgumentNullException.ThrowIfNull(held);
        var set = held.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Needs.Where(n => set.Contains(n.Key))
                .Select(n => new PermissionGap(n.Key, [.. n.Value.Where(p => !set.Contains(p))]))
                .Where(g => g.Missing.Count > 0)
                .OrderBy(g => g.Permission, StringComparer.Ordinal),
        ];
    }
}

/// <summary>A permission and the permissions it needs that the role does not hold.</summary>
public sealed record PermissionGap(string Permission, IReadOnlyList<string> Missing);
