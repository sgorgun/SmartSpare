using System.ComponentModel;
using System.Globalization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.Fleet;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Domain.Customers;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Infrastructure.Queries;
using SmartSpare.SharedKernel;
using SmartSpare.SharedKernel.MasterData;

namespace SmartSpare.Modules.Fleet.Features.Customers;

/// <summary>
/// The customer catalogue under <c>/api/v1/fleet/customers</c> (STAGE_7_PLAN 3.5 and 14.5, PR 7l1b), built by the
/// shared master-data mechanism (ADR 0025). The name is personal data: callers without
/// <see cref="Permissions.Fleet.Customer.ViewPersonalData"/> see it masked everywhere it leaves (list, detail, lookup,
/// CSV export; the audit trail and the history never hold it, no event carries it) and cannot write a customer. The code
/// is fixed for everyone. Archiving is refused with the reasons of <c>fleet.customer_archive_reasons</c>, which the
/// database trigger checks too (SS501).
/// </summary>
internal static class CustomerCatalog
{
    public const string Rules =
        "Permissions Fleet.Customer.View to read and .Create, .Edit, .Archive to change (default roles: every role reads; service engineers and "
        + "administrators change). A private farmer's name is personal data: without Fleet.Customer.ViewPersonalData it is shown as the code and the "
        + "initials (e.g. 'CUST-000142 · J. P.', nameMasked true); a company's name is not personal data and is shown as it is. Without the permission, "
        + "search matches the code and companies' names, sorting by name sorts by code, and creating, changing or importing customers is refused "
        + "(403 Catalog.PersonalDataRequired); the database checks the same permissions (SS301). The code never changes. An archived regional hub "
        + "cannot be chosen (422 SS500). A customer with active machines cannot be archived (409 SS501). An anonymised customer cannot be changed "
        + "(422 Fleet.CustomerAnonymised).";

    public static CatalogDefinition<Customer, long, CustomerDto, CustomerWrite> Definition { get; } = new()
    {
        Route = "/customers",
        ApiBase = "/api/v1/fleet",
        Tag = "Customers",
        Noun = "customer",
        OperationNoun = "Customer",
        ViewPermission = Permissions.Fleet.Customer.View,
        CreatePermission = Permissions.Fleet.Customer.Create,
        EditPermission = Permissions.Fleet.Customer.Edit,
        ArchivePermission = Permissions.Fleet.Customer.Archive,
        PersonalDataPermission = Permissions.Fleet.Customer.ViewPersonalData,
        AuditTable = "fleet." + Infrastructure.Persistence.Configurations.CustomerConfiguration.Table,
        Projection = c => new CustomerDto(c.Id, c.Code, c.Name, false, c.Kind == CustomerKind.Individual ? CustomerKinds.Individual : CustomerKinds.Company,
            c.RegionWarehouseId, c.FarmSizeHa, c.AnonymisedAt, c.IsArchived, Versions.Format(EF.Property<uint>(c, "xmin"))),
        VersionOf = c => c.Version,
        IdOf = c => c.Id.ToString(CultureInfo.InvariantCulture),
        Lookup = c => new CatalogLookupItem(c.Id, c.Code, c.Name, c.Kind == CustomerKind.Individual ? CustomerKinds.Individual : CustomerKinds.Company),
        Mask = Mask,
        MaskLookup = item => item.Detail == CustomerKinds.Individual ? item with { Name = CustomerName.Mask(item.Code, item.Name, CustomerKind.Individual) } : item,
        MaskedSearchFilter = pattern => c => EF.Functions.ILike(c.Code, pattern) || (c.Kind == CustomerKind.Company && EF.Functions.ILike(c.Name, pattern)),
        NormaliseCode = Customer.NormaliseCode,
        CodeFixedForEveryone = true,
        Create = w => Profile(w) is { IsSuccess: true } profile ? Customer.Create(w.Code, w.Name, profile.Value) : Customer.InvalidKind,
        Update = (customer, w) => Profile(w) is { IsSuccess: true } profile ? customer.Update(w.Name, profile.Value) : Customer.InvalidKind,
        ArchiveGuard = (services, customer, cancellationToken) =>
            CustomerArchiveReasons.LoadAsync(services.GetRequiredService<FleetDbContext>(), customer.Id, cancellationToken),
        Validator = new CustomerWriteValidator(),
        Csv = new CatalogCsv<CustomerDto, CustomerWrite>
        {
            // The hub by its code, which never changes, so a file can rely on it (product owner, 29 November 2026).
            Columns = ["code", "name", "kind", "region_warehouse_code", "farm_size_ha"],
            LoadReferences = async (services, cancellationToken) =>
            {
                var hubs = await services.GetRequiredService<FleetDbContext>().Set<WarehouseSnapshot>().AsNoTracking()
                    .Select(w => new { w.Code, w.WarehouseId }).ToListAsync(cancellationToken).ConfigureAwait(false);
                return new CsvReferences().With(Hubs, hubs.Select(w => new KeyValuePair<string, long>(w.Code, w.WarehouseId)));
            },
            ToRowWithReferences = (c, references) => [c.Code, c.Name, c.Kind, references.Code(Hubs, c.RegionWarehouseId),
                c.FarmSizeHa?.ToString(CultureInfo.InvariantCulture) ?? string.Empty],
            FromRowWithReferences = (row, references) => new CustomerWrite(
                row.Text("code") ?? string.Empty, row.Text("name") ?? string.Empty, row.Text("kind") ?? string.Empty,
                (short)(references.Resolve(row, "region_warehouse_code", Hubs) ?? 0),
                decimal.TryParse(row.Text("farm_size_ha"), NumberStyles.Number, CultureInfo.InvariantCulture, out var size) ? size : null),
            ExampleRow = ["CUST-000007", "Žalioji Lanka ŽŪB", "company", "KLP", "1250.5"],
        },
        FieldLabels = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["customer_code"] = "Code",
            ["kind"] = "Kind",
            ["region_warehouse_id"] = "Regional hub",
            ["farm_size_ha"] = "Farm size (ha)",
            ["anonymised_at"] = "Anonymised",
        },
        Rules = Rules,
        Example = new CustomerDto(7, "CUST-000007", "Žalioji Lanka ŽŪB", false, CustomerKinds.Company, 3, 1250.5m, null, false, "9120"),
        WriteExample = new CustomerWrite("CUST-000007", "Žalioji Lanka ŽŪB", CustomerKinds.Company, 3, 1250.5m),
        LookupExample = new CatalogLookupItem(7, "CUST-000007", "Žalioji Lanka ŽŪB", CustomerKinds.Company),
    };

    /// <summary>Reference set of the CSV: Fleet's warehouse copy, hub code ↔ id.</summary>
    private const string Hubs = "hub";

    /// <summary>The customer as a caller without the personal-data permission sees it: a company as it is, a private farmer masked.</summary>
    public static CustomerDto Mask(CustomerDto customer)
    {
        ArgumentNullException.ThrowIfNull(customer);
        var kind = customer.Kind == CustomerKinds.Individual ? CustomerKind.Individual : CustomerKind.Company;
        return CustomerName.IsMasked(kind) ? customer with { Name = CustomerName.Mask(customer.Code, customer.Name, kind), NameMasked = true } : customer;
    }

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapCatalog<FleetDbContext, Customer, long, CustomerDto, CustomerWrite>(Definition);
        AnonymiseCustomerEndpoint.Map(v1);
    }

    private static Result<CustomerProfile> Profile(CustomerWrite write)
    {
        var kind = Customer.ParseKind(write.Kind);
        return kind.IsFailure ? kind.Error : new CustomerProfile(kind.Value, write.RegionWarehouseId, write.FarmSizeHa);
    }
}

internal static class CustomerErrors
{
    public static readonly Error NotFound = Error.NotFound("Fleet.CustomerNotFound", "The customer does not exist.");

    public static readonly Error NotIndividual = Error.BusinessRule(
        "Fleet.CustomerNotIndividual", "Only a private farmer's personal data is anonymised; a company's name is not personal data.");
}

internal sealed record AnonymiseCustomerCommand(long CustomerId) : ICommand<CustomerDto>;

/// <summary>
/// Erases a private farmer's personal data (GDPR Art. 17, plan section 6 and 14.5) through <c>fleet.anonymise_customer</c>,
/// which needs Fleet.Customer.Anonymise and refuses a company in the database too (SS504): the name becomes "Anonymised
/// Customer" and the ERP hash goes; the row, its code and its machines stay. Repeating it changes nothing. The name was
/// never in the audit trail or an event, so nothing else holds it.
/// </summary>
internal sealed class AnonymiseCustomerHandler(FleetDbContext db, CustomerFunctions functions, ICurrentUser user)
    : ICommandHandler<AnonymiseCustomerCommand, CustomerDto>
{
    public async Task<Result<CustomerDto>> Handle(AnonymiseCustomerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var kind = await db.Set<Customer>().AsNoTracking().Where(c => c.Id == command.CustomerId).Select(c => (CustomerKind?)c.Kind)
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (kind is null)
        {
            return CustomerErrors.NotFound;
        }

        if (kind != CustomerKind.Individual)
        {
            return CustomerErrors.NotIndividual;
        }

        await functions.AnonymiseAsync(command.CustomerId, cancellationToken).ConfigureAwait(false);
        var customer = await db.Set<Customer>().AsNoTracking().Where(c => c.Id == command.CustomerId).Select(CustomerCatalog.Definition.Projection)
            .SingleAsync(cancellationToken).ConfigureAwait(false);
        return user.Permissions.Contains(Permissions.Fleet.Customer.ViewPersonalData) ? customer : CustomerCatalog.Mask(customer);
    }
}

/// <summary><c>POST /api/v1/fleet/customers/{id}/anonymise</c> (PR 7l1b).</summary>
internal static class AnonymiseCustomerEndpoint
{
    public static void Map(IEndpointRouteBuilder v1) =>
        v1.MapPost("/customers/{id:long}/anonymise", async (
                [Description("Customer id.")] long id, ICommandHandler<AnonymiseCustomerCommand, CustomerDto> handler, CancellationToken cancellationToken) =>
                (await handler.Handle(new AnonymiseCustomerCommand(id), cancellationToken).ConfigureAwait(false)).ToHttpResult())
            .RequireAuthorization(Permissions.Fleet.Customer.Anonymise)
            .WithTags("Customers")
            .WithName("AnonymiseCustomer")
            .WithSummary("Erases a customer's personal data (GDPR Art. 17).")
            .WithDescription("For a private farmer (kind individual; a company is 422 Fleet.CustomerNotIndividual, its name is not personal data). "
                + "The name becomes 'Anonymised Customer' and the ERP reference is erased; the row, its code, its machines and its history "
                + "stay. Repeating it changes nothing. An anonymised customer can be archived or restored but not changed. The name was never in the "
                + "audit trail or in an event, so nothing else holds it. Permission Fleet.Customer.Anonymise (default: the Administrator); the database "
                + "checks the same (SS301).")
            .Produces<CustomerDto>()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .WithResponseExample(StatusCodes.Status200OK, CustomerCatalog.Definition.Example with
            {
                Name = Customer.AnonymisedName,
                Kind = CustomerKinds.Individual,
                AnonymisedAt = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero),
            })
            .WithResponseExample(StatusCodes.Status404NotFound, OpenApiConventions.Problem(CustomerErrors.NotFound))
            .WithResponseExample(StatusCodes.Status422UnprocessableEntity, OpenApiConventions.Problem(CustomerErrors.NotIndividual));
}
