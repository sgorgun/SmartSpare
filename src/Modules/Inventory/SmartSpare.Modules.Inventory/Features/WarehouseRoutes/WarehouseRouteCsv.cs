using System.ComponentModel;
using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Inventory.Domain.Catalog;
using SmartSpare.Modules.Inventory.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Inventory.Features.WarehouseRoutes;

/// <summary>
/// The CSV of transport routes (STAGE_7_PLAN 3.1, PR 7j2b), in the shape of the catalogue CSV endpoints so the shared CSV
/// panel works unchanged. A row names a route by the codes of its two warehouses. It creates the route, or changes the
/// distance, transit time and cost of the same route. A row for an archived route, for an archived warehouse, or that
/// would change a route with open transfers is an error, with the rules the API uses. The 5 % gate and the rolled-back
/// dry run are those of every catalogue import.
/// </summary>
internal sealed class WarehouseRouteCsv(InventoryDbContext db, IUnitOfWork<InventoryDbContext> unitOfWork)
{
    public const string FromCode = "from_code";
    public const string ToCode = "to_code";
    public const string DistanceKm = "distance_km";
    public const string TransitHours = "transit_hours";
    public const string TransportCostEur = "transport_cost_eur";

    public static readonly IReadOnlyList<string> Columns = [FromCode, ToCode, DistanceKm, TransitHours, TransportCostEur];

    public static string Template() => CsvFile.Write(Columns, [["VLN", "KLP", "311", "5.5", "145"]]);

    public async Task<string> ExportAsync(CancellationToken cancellationToken)
    {
        var codes = await db.Set<Warehouse>().AsNoTracking().ToDictionaryAsync(w => w.Id, w => w.Code, cancellationToken).ConfigureAwait(false);
        var routes = await db.Set<WarehouseRoute>().AsNoTracking().Where(r => !r.IsArchived).ToListAsync(cancellationToken).ConfigureAwait(false);
        var rows = routes
            .Select(r => (From: codes[r.FromWarehouseId], To: codes[r.ToWarehouseId], Route: r))
            .OrderBy(r => r.From, StringComparer.Ordinal).ThenBy(r => r.To, StringComparer.Ordinal)
            .Select(r => (IReadOnlyList<string?>)
            [
                r.From, r.To, Number(r.Route.DistanceKm), Number(r.Route.TransitHours), Number(r.Route.TransportCostEur),
            ]);
        return CsvFile.Write(Columns, rows);
    }

    public async Task<Result<CatalogImportResult>> ImportAsync(string content, bool dryRun, CancellationToken cancellationToken)
    {
        var parsed = CsvFile.Parse(content, Columns, CatalogLimits.MaxCsvRows, "MasterData.Csv");
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        if (unitOfWork is not ITransactionalUnitOfWork transactional)
        {
            throw new InvalidOperationException("A route import needs a transactional unit of work, so that a dry run can be rolled back.");
        }

        try
        {
            return await transactional.ExecuteInTransactionAsync(
                ct => UpsertAsync(parsed.Value, dryRun, ct), result => result.IsSuccess && result.Value.Applied, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (DatabaseErrorMapper.ToError(exception) is { } error)
        {
            return error;
        }
    }

    private async Task<Result<CatalogImportResult>> UpsertAsync(CsvFile.Parsed file, bool dryRun, CancellationToken cancellationToken)
    {
        var warehouses = await db.Set<Warehouse>().AsNoTracking().ToDictionaryAsync(w => w.Code, cancellationToken).ConfigureAwait(false);
        var routes = await db.Set<WarehouseRoute>().ToListAsync(cancellationToken).ConfigureAwait(false);
        var open = await WarehouseRouteHandler.OpenTransfersByPairAsync(db, cancellationToken).ConfigureAwait(false);
        var check = Check(file, warehouses, routes, open);
        db.AddRange(check.Created);

        var errors = check.Errors;
        var withinGate = errors.Select(e => e.Line).Distinct().Count() <= file.Rows.Count * CatalogLimits.CsvErrorGate;
        if (withinGate)
        {
            // Saved even for a dry run, so the database's own rules answer the preview as they will the commit.
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }

        return new CatalogImportResult(dryRun, withinGate && !dryRun, file.Rows.Count, check.Created.Count, check.Updated, check.Unchanged, errors);
    }

    /// <summary>
    /// Checks every row against the loaded warehouses, routes and open transfers per pair, without the database: changes the
    /// tracked routes and returns the new ones (#63 coverage plan, PR 7k3c1).
    /// </summary>
    public static RouteImport Check(
        CsvFile.Parsed file, IReadOnlyDictionary<string, Warehouse> warehouses, IReadOnlyList<WarehouseRoute> routes,
        IReadOnlyDictionary<(short From, short To), int> openTransfers)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(routes);
        ArgumentNullException.ThrowIfNull(openTransfers);
        var seen = new Dictionary<(short, short), int>();
        var errors = new List<CatalogImportError>();
        var newRoutes = new List<WarehouseRoute>();
        int updated = 0, unchanged = 0;

        foreach (var (line, values) in file.Rows)
        {
            var row = new CsvRow(line, file.Columns, values);
            var from = Resolve(row, warehouses, FromCode);
            var to = Resolve(row, warehouses, ToCode);
            var terms = new RouteTerms(row.Number(DistanceKm) ?? 0, row.Number(TransitHours) ?? 0, row.Number(TransportCostEur) ?? -1);
            if (row.Errors.Count > 0 || from is null || to is null)
            {
                errors.AddRange(row.Errors);
                continue;
            }

            var candidate = WarehouseRoute.Create(from.Value, to.Value, terms);
            if (candidate.IsFailure)
            {
                errors.Add(new CatalogImportError(line, Column(candidate.Error), "INVALID", candidate.Error.Description));
                continue;
            }

            if (seen.TryGetValue((from.Value, to.Value), out var first))
            {
                errors.Add(new CatalogImportError(line, ToCode, "DUPLICATE", $"This route is already on line {first}."));
                continue;
            }

            seen[(from.Value, to.Value)] = line;
            var existing = routes.FirstOrDefault(r => r.FromWarehouseId == from.Value && r.ToWarehouseId == to.Value);
            if (existing is null)
            {
                newRoutes.Add(candidate.Value);
                continue;
            }

            if (existing.IsArchived)
            {
                errors.Add(new CatalogImportError(line, ToCode, "ARCHIVED", "The route is archived; restore it on the warehouse page first."));
                continue;
            }

            var differs = existing.DistanceKm != terms.DistanceKm || existing.TransitHours != terms.TransitHours || existing.TransportCostEur != terms.TransportCostEur;
            if (differs && openTransfers.TryGetValue((from.Value, to.Value), out var open) && open > 0)
            {
                errors.Add(new CatalogImportError(line, DistanceKm, "IN_USE", RouteErrors.InUse(open).Description));
                continue;
            }

            if (existing.Change(terms).Value)
            {
                updated++;
            }
            else
            {
                unchanged++;
            }
        }

        errors.Sort((a, b) => a.Line.CompareTo(b.Line));
        return new RouteImport(errors, newRoutes, updated, unchanged);
    }

    private static short? Resolve(CsvRow row, IReadOnlyDictionary<string, Warehouse> warehouses, string column)
    {
        var code = row.Text(column)?.ToUpperInvariant();
        if (code is null)
        {
            row.Error(column, "REQUIRED", "Name both warehouses by code.");
            return null;
        }

        if (!warehouses.TryGetValue(code, out var warehouse))
        {
            row.Error(column, "UNKNOWN_REF", $"There is no warehouse {code}.");
            return null;
        }

        if (warehouse.IsArchived)
        {
            row.Error(column, "ARCHIVED", $"The warehouse {code} is archived and gets no routes.");
            return null;
        }

        return warehouse.Id;
    }

    private static string Column(Error error) => error.Code switch
    {
        "Inventory.InvalidRouteTransit" => TransitHours,
        "Inventory.InvalidRouteCost" => TransportCostEur,
        "Inventory.RouteSameWarehouse" => ToCode,
        _ => DistanceKm,
    };

    private static string Number(decimal value) => value.ToString("0.##", CultureInfo.InvariantCulture);
}

/// <summary>What a route import does: row errors, new routes and the counts.</summary>
internal sealed record RouteImport(List<CatalogImportError> Errors, List<WarehouseRoute> Created, int Updated, int Unchanged);

/// <summary>The CSV endpoints of transport routes, in the catalogue CSV shape (template, export, import with a dry run).</summary>
internal static class WarehouseRouteCsvEndpoints
{
    private static readonly string ColumnList = string.Join(", ", WarehouseRouteCsv.Columns);

    public static void Map(IEndpointRouteBuilder v1)
    {
        v1.MapGet("/warehouse-routes/csv/template", () => File(WarehouseRouteCsv.Template(), "warehouse-routes-template.csv"))
            .RequireAuthorization(Permissions.Inventory.Warehouse.View)
            .WithTags("Warehouses")
            .WithName("GetWarehouseRouteCsvTemplate")
            .WithSummary("Downloads the CSV template of transport routes.")
            .WithDescription($"UTF-8 CSV with the header ({ColumnList}) and one example row. Permission Inventory.Warehouse.View.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapGet("/warehouse-routes/csv", async (HttpContext http, CancellationToken cancellationToken) =>
                File(await http.RequestServices.GetRequiredService<WarehouseRouteCsv>().ExportAsync(cancellationToken).ConfigureAwait(false), "warehouse-routes.csv"))
            .RequireAuthorization(Permissions.Inventory.Warehouse.View)
            .WithTags("Warehouses")
            .WithName("ExportWarehouseRoutes")
            .WithSummary("Exports every active transport route as CSV.")
            .WithDescription($"Every active route by the codes of its warehouses, with the template's columns ({ColumnList}); the file imports back without changes. Permission Inventory.Warehouse.View.")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapPost("/warehouse-routes/csv", async (
                HttpContext http,
                [Description("The CSV file, UTF-8, at most 10 MB and 50,000 rows.")] IFormFile file,
                CancellationToken cancellationToken,
                [Description("true runs the whole import and rolls it back: the answer is what the import would do.")] bool dryRun = false) =>
            {
                if (file.Length > CatalogLimits.MaxCsvBytes)
                {
                    return Error.Validation("MasterData.CsvTooLarge", "The file is larger than 10 MB.").ToProblem();
                }

                using var buffer = new MemoryStream();
                await file.CopyToAsync(buffer, cancellationToken).ConfigureAwait(false);
                string text;
                try
                {
                    text = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(buffer.ToArray());
                }
                catch (DecoderFallbackException)
                {
                    return Error.Validation("MasterData.CsvEncoding", "The file is not UTF-8.").ToProblem();
                }

                return (await http.RequestServices.GetRequiredService<WarehouseRouteCsv>().ImportAsync(text, dryRun, cancellationToken).ConfigureAwait(false)).ToHttpResult();
            })
            .RequireAuthorization(Permissions.Inventory.Warehouse.Edit)
            .RequireRateLimiting(CatalogCsvEndpoints.RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(CatalogLimits.MaxCsvBytes + (64 * 1024)))
            .DisableAntiforgery()
            .WithTags("Warehouses")
            .WithName("ImportWarehouseRoutes")
            .WithSummary("Imports transport routes from CSV, or previews the import.")
            .WithDescription(
                $"Multipart form with file: UTF-8 CSV, comma or semicolon separated, header {ColumnList} in any order. Each row names a route by the codes "
                + "of its warehouses and creates it, or changes the distance, transit time and cost of the same route; rows equal to the stored route are "
                + "counted, not written. Row errors name the line, the column and the rule: UNKNOWN_REF and ARCHIVED warehouses, an ARCHIVED route, "
                + "INVALID values, DUPLICATE routes in the file, IN_USE (a change while open transfers run between the pair in this direction). If more "
                + "than 5 % of the rows have errors nothing is written (200, applied false). With dryRun=true the import runs in full and is rolled back. "
                + "At most 10 MB, 50,000 rows and 5 imports a minute. Permission Inventory.Warehouse.Edit.")
            .Produces<CatalogImportResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithResponseExample(StatusCodes.Status200OK, new CatalogImportResult(true, false, 42, 2, 3, 37,
                [new CatalogImportError(9, WarehouseRouteCsv.DistanceKm, "IN_USE", RouteErrors.InUse(1).Description)]));
    }

    private static IResult File(string text, string name) =>
        Results.File(Encoding.UTF8.GetBytes(text), "text/csv; charset=utf-8", name);
}
