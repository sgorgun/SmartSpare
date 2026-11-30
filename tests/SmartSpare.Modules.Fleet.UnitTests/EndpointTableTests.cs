using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using SmartSpare.ApiContracts.Authorization;

namespace SmartSpare.Modules.Fleet;

/// <summary>
/// The Fleet endpoint table, read without a server: every versioned endpoint is named, documented and behind a policy
/// (ADR 0019, STAGE_6_PLAN 4).
/// </summary>
public sealed class EndpointTableTests
{
    private static readonly IReadOnlyList<RouteEndpoint> Endpoints = Map();

    public static TheoryData<string> VersionedRoutes => [.. Endpoints.Select(Describe)];

    [Fact]
    public void The_api_is_mapped() =>
        Endpoints.Select(Describe).ShouldBe(
        [
            "GET /api/v1/fleet/machines",
            "GET /api/v1/fleet/machines/{id:long}",
            "GET /api/v1/fleet/machines/{id:long}/readings",
            "GET /api/v1/fleet/maintenance/due",
            "GET /api/v1/fleet/maintenance-plans",
            "POST /api/v1/fleet/machines/{id:long}/readings",
            "GET /api/v1/fleet/service-orders",
            "GET /api/v1/fleet/service-orders/{id:long}",
            "POST /api/v1/fleet/service-orders",
            "POST /api/v1/fleet/service-orders/{id:long}/start",
            "POST /api/v1/fleet/service-orders/{id:long}/complete",
            "PUT /api/v1/fleet/service-orders/{id:long}/lines",
            "POST /api/v1/fleet/service-orders/{id:long}/cancel",

            // PR 7l1b: the customer catalogue (ADR 0025) and its anonymisation.
            "GET /api/v1/fleet/customers",
            "GET /api/v1/fleet/customers/lookup",
            "GET /api/v1/fleet/customers/{id:long}",
            "GET /api/v1/fleet/customers/{id:long}/history",
            "POST /api/v1/fleet/customers",
            "PUT /api/v1/fleet/customers/{id:long}",
            "POST /api/v1/fleet/customers/{id:long}/archive",
            "POST /api/v1/fleet/customers/{id:long}/restore",
            "GET /api/v1/fleet/customers/csv/template",
            "GET /api/v1/fleet/customers/csv",
            "POST /api/v1/fleet/customers/csv",
            "POST /api/v1/fleet/customers/{id:long}/anonymise",

            // PR 7l2a: the machine model catalogue.
            "GET /api/v1/fleet/machine-models",
            "GET /api/v1/fleet/machine-models/lookup",
            "GET /api/v1/fleet/machine-models/{id:long}",
            "GET /api/v1/fleet/machine-models/{id:long}/history",
            "POST /api/v1/fleet/machine-models",
            "PUT /api/v1/fleet/machine-models/{id:long}",
            "POST /api/v1/fleet/machine-models/{id:long}/archive",
            "POST /api/v1/fleet/machine-models/{id:long}/restore",
            "GET /api/v1/fleet/machine-models/csv/template",
            "GET /api/v1/fleet/machine-models/csv",
            "POST /api/v1/fleet/machine-models/csv",

            // PR 7l2b: the machine catalogue beside the machine list and card.
            "GET /api/v1/fleet/machines/lookup",
            "GET /api/v1/fleet/machines/{id:long}/history",
            "POST /api/v1/fleet/machines",
            "PUT /api/v1/fleet/machines/{id:long}",
            "POST /api/v1/fleet/machines/{id:long}/archive",
            "POST /api/v1/fleet/machines/{id:long}/restore",
            "GET /api/v1/fleet/machines/csv/template",
            "GET /api/v1/fleet/machines/csv",
            "POST /api/v1/fleet/machines/csv",

            // PR 7l3a: read-only reference data for the machine model and machine editors.
            "GET /api/v1/fleet/machine-types",
            "GET /api/v1/fleet/operating-conditions",

            // PR 7m1: the service work catalogue.
            "GET /api/v1/fleet/service-works",
            "GET /api/v1/fleet/service-works/lookup",
            "GET /api/v1/fleet/machines/{id:long}/service-works/lookup",   // PR 7n2b: the repair form's works picker
            "GET /api/v1/fleet/service-works/{id:long}",
            "GET /api/v1/fleet/service-works/{id:long}/history",
            "POST /api/v1/fleet/service-works",
            "PUT /api/v1/fleet/service-works/{id:long}",
            "POST /api/v1/fleet/service-works/{id:long}/archive",
            "POST /api/v1/fleet/service-works/{id:long}/restore",
            "GET /api/v1/fleet/service-works/csv/template",
            "GET /api/v1/fleet/service-works/csv",
            "POST /api/v1/fleet/service-works/csv",
        ], ignoreOrder: true);

    [Theory]
    [MemberData(nameof(VersionedRoutes))]
    public void Every_versioned_endpoint_is_named_documented_and_authorized(string route)
    {
        var endpoint = Endpoints.Single(e => Describe(e) == route);

        endpoint.Metadata.GetMetadata<IEndpointNameMetadata>().ShouldNotBeNull(route);
        endpoint.Metadata.GetMetadata<IEndpointSummaryMetadata>()!.Summary.ShouldNotBeNullOrWhiteSpace(route);
        endpoint.Metadata.GetMetadata<IEndpointDescriptionMetadata>()!.Description.ShouldNotBeNullOrWhiteSpace(route);
        var expected = route switch
        {
            _ when route.StartsWith("GET /api/v1/fleet/service-orders", StringComparison.Ordinal) => Permissions.Fleet.ServiceOrder.View,
            _ when route.StartsWith("GET /api/v1/fleet/customers", StringComparison.Ordinal) => Permissions.Fleet.Customer.View,
            _ when route.StartsWith("GET /api/v1/fleet/machine-models", StringComparison.Ordinal) => Permissions.Fleet.MachineModel.View,
            "GET /api/v1/fleet/machine-types" or "GET /api/v1/fleet/operating-conditions" => Permissions.Fleet.MachineModel.View,
            _ when route.StartsWith("GET /api/v1/fleet/service-works", StringComparison.Ordinal) => Permissions.Fleet.ServiceWork.View,
            "GET /api/v1/fleet/machines/{id:long}/service-works/lookup" => Permissions.Fleet.ServiceWork.View,
            "POST /api/v1/fleet/service-works" => Permissions.Fleet.ServiceWork.Create,
            "PUT /api/v1/fleet/service-works/{id:long}" or "POST /api/v1/fleet/service-works/csv" => Permissions.Fleet.ServiceWork.Edit,
            "POST /api/v1/fleet/service-works/{id:long}/archive" or "POST /api/v1/fleet/service-works/{id:long}/restore" => Permissions.Fleet.ServiceWork.Archive,
            "POST /api/v1/fleet/machine-models" => Permissions.Fleet.MachineModel.Create,
            "PUT /api/v1/fleet/machine-models/{id:long}" or "POST /api/v1/fleet/machine-models/csv" => Permissions.Fleet.MachineModel.Edit,
            "POST /api/v1/fleet/machine-models/{id:long}/archive" or "POST /api/v1/fleet/machine-models/{id:long}/restore" => Permissions.Fleet.MachineModel.Archive,
            "POST /api/v1/fleet/machines" => Permissions.Fleet.Machine.Create,
            "PUT /api/v1/fleet/machines/{id:long}" or "POST /api/v1/fleet/machines/csv" => Permissions.Fleet.Machine.Edit,
            "POST /api/v1/fleet/machines/{id:long}/archive" or "POST /api/v1/fleet/machines/{id:long}/restore" => Permissions.Fleet.Machine.Archive,
            "POST /api/v1/fleet/customers" => Permissions.Fleet.Customer.Create,
            "PUT /api/v1/fleet/customers/{id:long}" or "POST /api/v1/fleet/customers/csv" => Permissions.Fleet.Customer.Edit,
            "POST /api/v1/fleet/customers/{id:long}/archive" or "POST /api/v1/fleet/customers/{id:long}/restore" => Permissions.Fleet.Customer.Archive,
            "POST /api/v1/fleet/customers/{id:long}/anonymise" => Permissions.Fleet.Customer.Anonymise,
            _ when route.StartsWith("GET ", StringComparison.Ordinal) => Permissions.Fleet.Machine.View,
            "POST /api/v1/fleet/service-orders" => Permissions.Fleet.ServiceOrder.Create,
            "POST /api/v1/fleet/service-orders/{id:long}/cancel" => Permissions.Fleet.ServiceOrder.Cancel,
            "PUT /api/v1/fleet/service-orders/{id:long}/lines" => Permissions.Fleet.ServiceOrder.Edit,
            "POST /api/v1/fleet/service-orders/{id:long}/start" => Permissions.Fleet.ServiceOrder.Start,
            "POST /api/v1/fleet/service-orders/{id:long}/complete" => Permissions.Fleet.ServiceOrder.Complete,
            _ => Permissions.Fleet.EngineHours.Record,
        };
        endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>().ShouldHaveSingleItem().Policy.ShouldBe(expected, route);
        endpoint.Metadata.GetOrderedMetadata<IProducesResponseTypeMetadata>().Select(p => p.StatusCode)
            .ShouldContain(StatusCodes.Status401Unauthorized, route);
    }

    [Fact]
    public void Every_default_role_may_read_the_fleet() =>
        AppRoles.All.ShouldAllBe(r => DefaultRoles.Bundles[r].Contains(Permissions.Fleet.Machine.View) && DefaultRoles.Bundles[r].Contains(Permissions.Fleet.ServiceOrder.View)
                                      && DefaultRoles.Bundles[r].Contains(Permissions.Fleet.Customer.View));

    /// <summary>Plan 14.5: service engineers and administrators maintain customers and see their names; only the administrator anonymises.</summary>
    [Fact]
    public void Customers_are_maintained_by_service_engineers_and_administrators_and_anonymised_by_administrators()
    {
        string[] maintain = [Permissions.Fleet.Customer.Create, Permissions.Fleet.Customer.Edit, Permissions.Fleet.Customer.Archive, Permissions.Fleet.Customer.ViewPersonalData];

        AppRoles.All.Where(r => maintain.All(p => DefaultRoles.Bundles[r].Contains(p))).Order(StringComparer.Ordinal)
            .ShouldBe([AppRoles.Administrator, AppRoles.ServiceEngineer]);
        AppRoles.All.Where(r => DefaultRoles.Bundles[r].Contains(Permissions.Fleet.Customer.Anonymise)).ShouldBe([AppRoles.Administrator]);
        PermissionDependencies.Gaps(DefaultRoles.Bundles[AppRoles.ServiceEngineer]).ShouldBeEmpty("whoever writes a customer sees the real name");
        PermissionDependencies.Gaps([Permissions.Fleet.Customer.View, Permissions.Fleet.Customer.Edit])
            .ShouldHaveSingleItem().Missing.ShouldBe([Permissions.Fleet.Customer.ViewPersonalData]);
    }

    private static string Describe(RouteEndpoint endpoint) =>
        $"{endpoint.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Single()} {endpoint.RoutePattern.RawText}";

    private static List<RouteEndpoint> Map()
    {
        // The module's services are registered (no database is contacted), so handler parameters bind as services.
        var builder = WebApplication.CreateBuilder();
        var installer = new FleetModuleInstaller();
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
