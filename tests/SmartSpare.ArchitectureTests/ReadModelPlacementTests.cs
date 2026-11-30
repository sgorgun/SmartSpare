using SmartSpare.Infrastructure.Messaging;

namespace SmartSpare.ArchitectureTests;

/// <summary>
/// Where reads live (ARCHITECTURE_DECISIONS section 3; product owner, 30 November 2026, after 7q1): a query handler only
/// reads, so it is data access and belongs to the module's Infrastructure (Inventory's <c>Infrastructure/Queries</c> is the
/// model); Features hold the query, the endpoint and the commands, Domain the rules. A reader placed in Features or Domain
/// is caught here at once, not by a later drop of the business-logic metric (#63). The rules a reader needs are pure
/// functions in Domain with their own unit tests.
/// </summary>
public sealed class ReadModelPlacementTests
{
    /// <summary>
    /// Readers still in Features from before this rule, each to move to Infrastructure (tracked in #285); the list only
    /// shrinks. The ping handlers are the template's diagnostic slice and stay with their endpoint.
    /// </summary>
    private static readonly HashSet<string> Exceptions = new(StringComparer.Ordinal)
    {
        "SmartSpare.Modules.Procurement.Features.ApprovalThresholds.ApprovalThresholdHandler",
        "SmartSpare.Modules.Procurement.Features.LeadTimes.LeadTimePolicyHandler",
        "SmartSpare.Modules.Procurement.Features.PartSuppliers.PartSupplierHandler",
        "SmartSpare.Modules.Procurement.Features.PurchaseOrders.PurchaseOrderReader",
        "SmartSpare.Modules.Procurement.Features.SupplierContacts.SupplierContactHandler",
        "SmartSpare.Modules.Procurement.Features.SupplierPrices.SupplierPriceHandler",
        "SmartSpare.Modules.Procurement.Features.SupplierResponsibles.SupplierResponsibleHandler",
        "SmartSpare.Modules.Inventory.Features.WarehouseRoutes.WarehouseRouteHandler",
        "SmartSpare.Modules.Fleet.Features.ServiceWorks.LookupMachineServiceWorksQueryHandler",
    };

    [Theory]
    [MemberData(nameof(Solution.ModuleNames), MemberType = typeof(Solution))]
    public void Query_handlers_live_in_Infrastructure(string name)
    {
        var module = Solution.Get(name);

        var misplaced = module.Implementation.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false }
                        && t.GetInterfaces().Any(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IQueryHandler<,>)))
            .Where(t => t.Namespace?.Contains(".Infrastructure", StringComparison.Ordinal) != true
                        && t.Namespace?.EndsWith(".Features.Ping", StringComparison.Ordinal) != true)
            .Select(t => t.FullName!)
            .Where(n => !Exceptions.Contains(n))
            .Order(StringComparer.Ordinal)
            .ToList();

        misplaced.ShouldBeEmpty($"query handlers of {name} outside Infrastructure: move them to Infrastructure/Queries");
    }

    [Fact]
    public void The_exceptions_only_name_handlers_that_are_still_misplaced()
    {
        var existing = Solution.Modules.SelectMany(m => m.Implementation.GetTypes())
            .Where(t => t.Namespace?.Contains(".Infrastructure", StringComparison.Ordinal) != true)
            .Select(t => t.FullName!)
            .ToHashSet(StringComparer.Ordinal);

        Exceptions.Where(e => !existing.Contains(e)).ShouldBeEmpty("a moved or removed reader leaves the exception list");
    }
}
