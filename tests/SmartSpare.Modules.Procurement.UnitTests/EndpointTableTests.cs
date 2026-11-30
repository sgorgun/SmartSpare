using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;

namespace SmartSpare.Modules.Procurement;

/// <summary>
/// The Procurement endpoint table, read without a server: every versioned endpoint is named, documented and behind one
/// of the supplier permissions (ADR 0019, ADR 0030 decision 6).
/// </summary>
public sealed class EndpointTableTests
{
    private static readonly IReadOnlyList<RouteEndpoint> Endpoints = Map();

    public static TheoryData<string> VersionedRoutes => [.. Endpoints.Select(Describe)];

    [Fact]
    public void The_contact_endpoints_of_PR_7k2_are_mapped() =>
        Endpoints.Select(Describe).Where(r => r.Contains("/contacts", StringComparison.Ordinal)).ShouldBe(
        [
            "GET /api/v1/procurement/suppliers/{id:int}/contacts",
            "POST /api/v1/procurement/suppliers/{id:int}/contacts",
            "PUT /api/v1/procurement/suppliers/{id:int}/contacts/{contactId:long}",
            "POST /api/v1/procurement/suppliers/{id:int}/contacts/{contactId:long}/anonymise",
        ], ignoreOrder: true);

    [Theory]
    [MemberData(nameof(VersionedRoutes))]
    public void Every_versioned_endpoint_is_named_documented_and_authorized(string route)
    {
        var endpoint = Endpoints.Single(e => Describe(e) == route);

        endpoint.Metadata.GetMetadata<IEndpointNameMetadata>().ShouldNotBeNull(route);
        endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>()!.Summary.ShouldNotBeNullOrWhiteSpace(route);
        endpoint.Metadata.GetMetadata<IEndpointDescriptionMetadata>()!.Description.ShouldNotBeNullOrWhiteSpace(route);
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldHaveSingleItem().Policy.ShouldBeOneOf(
            Permissions.Procurement.Supplier.View, Permissions.Procurement.Supplier.Create,
            Permissions.Procurement.Supplier.Edit, Permissions.Procurement.Supplier.Archive,
            Permissions.Procurement.PurchaseOrder.View, Permissions.Procurement.ApprovalThreshold.Edit,   // PR 7o1a
            Permissions.Procurement.PurchaseOrder.Create,   // PR 7o1b
            Permissions.Procurement.PurchaseOrder.Approve, Permissions.Procurement.PurchaseOrder.Cancel,   // PR 7o2
            Permissions.Procurement.PurchaseOrder.Receive);   // PR 7q1
        endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().Select(p => p.StatusCode)
            .ShouldContain(StatusCodes.Status401Unauthorized, route);
    }

    [Fact]
    public void The_thresholds_are_read_by_every_role_and_set_only_with_their_own_permission()
    {
        // STAGE_7_PLAN 14.12 (PR 7o1a): changing a threshold needs its own permission, administrators by default.
        var routes = Endpoints.Where(e => e.RoutePattern.RawText!.Contains("approval-thresholds", StringComparison.Ordinal))
            .ToDictionary(Describe, e => e.Metadata.GetOrderedMetadata<IAuthorizeData>().Single().Policy);
        routes.ShouldBe(new Dictionary<string, string?>
        {
            ["GET /api/v1/procurement/approval-thresholds"] = Permissions.Procurement.PurchaseOrder.View,
            ["PUT /api/v1/procurement/approval-thresholds/{currency}"] = Permissions.Procurement.ApprovalThreshold.Edit,
            ["DELETE /api/v1/procurement/approval-thresholds/{currency}"] = Permissions.Procurement.ApprovalThreshold.Edit,
        }, ignoreOrder: true);
        AppRoles.All.ShouldAllBe(r => DefaultRoles.Bundles[r].Contains(Permissions.Procurement.PurchaseOrder.View));
        AppRoles.All.Where(r => DefaultRoles.Bundles[r].Contains(Permissions.Procurement.ApprovalThreshold.Edit)).ShouldBe([AppRoles.Administrator]);
    }

    [Fact]
    public void Every_default_role_reads_suppliers_and_only_the_administrator_maintains_them()
    {
        AppRoles.All.ShouldAllBe(r => DefaultRoles.Bundles[r].Contains(Permissions.Procurement.Supplier.View));
        string[] writes = [Permissions.Procurement.Supplier.Create, Permissions.Procurement.Supplier.Edit, Permissions.Procurement.Supplier.Archive];
        AppRoles.All.Where(r => writes.Any(DefaultRoles.Bundles[r].Contains)).ShouldBe([AppRoles.Administrator]);
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single()} {endpoint.RoutePattern.RawText}";

    private static List<RouteEndpoint> Map()
    {
        // The module's services are registered (no database is contacted), so handler parameters bind as services.
        var builder = WebApplication.CreateBuilder();
        var installer = new ProcurementModuleInstaller();
        installer.AddServices(builder.Services, builder.Configuration);
        var app = builder.Build();
        installer.MapEndpoints(app);
        return
        [
            .. ((IEndpointRouteBuilder)app).DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
                .Where(e => e.RoutePattern.RawText!.StartsWith("/api/v1/", StringComparison.Ordinal)),
        ];
    }
}
