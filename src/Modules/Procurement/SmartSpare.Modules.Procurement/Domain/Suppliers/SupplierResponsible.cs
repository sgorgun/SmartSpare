using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Domain.Suppliers;

/// <summary>
/// A responsible employee of a supplier (<c>procurement.supplier_responsible</c>, STAGE_7_PLAN 3.7, PR 7k4a): a buyer or an
/// account manager. These roles grant no rights, so nothing reaches Identity; the employee is an id checked against
/// Procurement's employee copy (ADR 0029 amendment 2).
/// </summary>
internal sealed class SupplierResponsible : Entity<long>
{
    public const string RecordKind = "supplier";

    private SupplierResponsible()
        : base(default) => Role = null!;

    public SupplierResponsible(int supplierId, Guid employeeId, string role, Guid? createdBy)
        : base(default)
    {
        SupplierId = supplierId;
        EmployeeId = employeeId;
        Role = role;
        CreatedBy = createdBy;
    }

    public int SupplierId { get; private set; }

    public Guid EmployeeId { get; private set; }

    public string Role { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedBy { get; private set; }
}

/// <summary>An employee in a supplier role.</summary>
internal sealed record SupplierAssignment(Guid EmployeeId, string Role);

/// <summary>Replacing a supplier's responsibles: what is added and removed (each employee and role pair once).</summary>
internal static class SupplierResponsibleRules
{
    public static readonly Error UnknownRole = Error.Validation("Procurement.UnknownRole", "The role is not a role of suppliers.");

    /// <summary>The pairs to add and remove to turn <paramref name="current"/> into <paramref name="requested"/>, roles in capitals.</summary>
    public static Result<(IReadOnlyList<SupplierAssignment> Added, IReadOnlyList<SupplierAssignment> Removed)> Replace(
        IReadOnlyCollection<SupplierAssignment> current, IEnumerable<SupplierAssignment> requested, IReadOnlySet<string> roles)
    {
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(requested);
        ArgumentNullException.ThrowIfNull(roles);
        var target = requested.Select(r => r with { Role = r.Role.Trim().ToUpperInvariant() }).Distinct().ToList();
        if (target.Any(r => !roles.Contains(r.Role)))
        {
            return UnknownRole;
        }

        return (target.Except(current).ToList(), current.Except(target).ToList());
    }
}
