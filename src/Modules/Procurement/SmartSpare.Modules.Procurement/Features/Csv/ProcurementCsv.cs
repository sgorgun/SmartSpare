using System.ComponentModel;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.Authorization;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.Http;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;
using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Features.Csv;

/// <summary>A CSV of Procurement in the catalogue CSV shape (template, export, import with a rolled-back dry run, PR 7k3b).</summary>
internal interface IProcurementCsv
{
    IReadOnlyList<string> Columns { get; }

    IReadOnlyList<string> Optional { get; }

    string Template();

    Task<string> ExportAsync(CancellationToken cancellationToken);

    Task<CatalogImportResult> UpsertAsync(CsvFile.Parsed file, CancellationToken cancellationToken);
}

/// <summary>
/// What both Procurement CSVs share: the keys rows name records by (supplier code; brand code and OEM number from
/// Procurement's part copy), the import transaction with the 5 % gate and the dry run, and the endpoint mapping.
/// </summary>
internal static class ProcurementCsv
{
    public const string SupplierCode = "supplier_code";
    public const string BrandCode = "brand_code";
    public const string OemPartNumber = "oem_part_number";

    public static async Task<Result<CatalogImportResult>> ImportAsync(
        IProcurementCsv csv, IUnitOfWork<ProcurementDbContext> unitOfWork, string content, bool dryRun, CancellationToken cancellationToken)
    {
        var parsed = CsvFile.Parse(content, csv.Columns, CatalogLimits.MaxCsvRows, "MasterData.Csv", csv.Optional);
        if (parsed.IsFailure)
        {
            return parsed.Error;
        }

        if (unitOfWork is not ITransactionalUnitOfWork transactional)
        {
            throw new InvalidOperationException("A CSV import needs a transactional unit of work, so that a dry run can be rolled back.");
        }

        try
        {
            return await transactional.ExecuteInTransactionAsync<Result<CatalogImportResult>>(
                async ct =>
                {
                    var result = await csv.UpsertAsync(parsed.Value, ct).ConfigureAwait(false);
                    return result with { DryRun = dryRun, Applied = result.Applied && !dryRun };
                },
                result => result.IsSuccess && result.Value.Applied, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception exception) when (DatabaseErrorMapper.ToError(exception) is { } error)
        {
            return error;
        }
    }

    /// <summary>
    /// The result of an import whose rows were checked: within the 5 % gate the changes are written (even for a dry run, so
    /// the database answers the preview as it will the commit). <paramref name="secondPass"/>, if given, runs after the
    /// first save and is saved too: changes that need the first ones in the database before them.
    /// </summary>
    public static async Task<CatalogImportResult> FinishAsync(
        IUnitOfWork unitOfWork, CsvFile.Parsed file, List<CatalogImportError> errors, (int Created, int Updated, int Unchanged) counts,
        Action? secondPass, CancellationToken cancellationToken)
    {
        errors.Sort((a, b) => a.Line.CompareTo(b.Line));
        var withinGate = errors.Select(e => e.Line).Distinct().Count() <= file.Rows.Count * CatalogLimits.CsvErrorGate;
        if (withinGate)
        {
            await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            if (secondPass is not null)
            {
                secondPass();
                await unitOfWork.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            }
        }

        return new CatalogImportResult(false, withinGate, file.Rows.Count, counts.Created, counts.Updated, counts.Unchanged, errors);
    }

    /// <summary>Suppliers by code.</summary>
    public static async Task<Dictionary<string, Supplier>> SuppliersAsync(ProcurementDbContext db, CancellationToken cancellationToken) =>
        await db.Set<Supplier>().AsNoTracking().ToDictionaryAsync(s => s.Code, StringComparer.Ordinal, cancellationToken).ConfigureAwait(false);

    /// <summary>Parts of Procurement's copy by brand code and OEM number.</summary>
    public static async Task<Dictionary<(string Brand, string Oem), PartSnapshot>> PartsAsync(ProcurementDbContext db, CancellationToken cancellationToken) =>
        (await db.Set<PartSnapshot>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false))
            .ToDictionary(p => (p.BrandCode, p.OemPartNumber));

    /// <summary>The supplier a row names, or an error on the row.</summary>
    public static Supplier? Supplier(CsvRow row, IReadOnlyDictionary<string, Supplier> suppliers)
    {
        var code = row.Text(SupplierCode)?.ToUpperInvariant();
        if (code is null)
        {
            row.Error(SupplierCode, "REQUIRED", "Name the supplier by its code.");
            return null;
        }

        if (!suppliers.TryGetValue(code, out var supplier))
        {
            row.Error(SupplierCode, "UNKNOWN_REF", $"There is no supplier {code}.");
            return null;
        }

        if (supplier.IsArchived)
        {
            row.Error(SupplierCode, "ARCHIVED", $"The supplier {code} is archived.");
            return null;
        }

        return supplier;
    }

    /// <summary>The part a row names by brand and OEM number, or an error on the row.</summary>
    public static PartSnapshot? Part(CsvRow row, IReadOnlyDictionary<(string Brand, string Oem), PartSnapshot> parts)
    {
        var brand = row.Text(BrandCode)?.ToUpperInvariant();
        var oem = row.Text(OemPartNumber)?.ToUpperInvariant();
        if (brand is null || oem is null)
        {
            row.Error(brand is null ? BrandCode : OemPartNumber, "REQUIRED", "Name the part by brand code and OEM part number.");
            return null;
        }

        if (!parts.TryGetValue((brand, oem), out var part))
        {
            row.Error(OemPartNumber, "UNKNOWN_REF", $"There is no part {oem} of brand {brand} (or it has not reached Procurement yet).");
            return null;
        }

        if (!part.IsActive)
        {
            row.Error(OemPartNumber, "ARCHIVED", $"The part {oem} of brand {brand} is archived.");
            return null;
        }

        return part;
    }

    /// <summary>Maps the template, export and import endpoints of a CSV under <paramref name="route"/>.</summary>
    public static void Map<TCsv>(IEndpointRouteBuilder v1, string route, string what, string name, string rules)
        where TCsv : IProcurementCsv
    {
        v1.MapGet($"/{route}/csv/template", (TCsv csv) => File(csv.Template(), $"{route}-template.csv"))
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName($"Get{name}CsvTemplate")
            .WithSummary($"Downloads the CSV template of {what}.")
            .WithDescription($"UTF-8 CSV with the header and one example row. Permission Procurement.Supplier.View. {rules}")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapGet($"/{route}/csv", async (TCsv csv, CancellationToken cancellationToken) => File(await csv.ExportAsync(cancellationToken).ConfigureAwait(false), $"{route}.csv"))
            .RequireAuthorization(Permissions.Procurement.Supplier.View)
            .WithTags("Suppliers")
            .WithName($"Export{name}")
            .WithSummary($"Exports {what} as CSV.")
            .WithDescription($"With the template's columns; the file imports back without changes. Permission Procurement.Supplier.View. {rules}")
            .Produces(StatusCodes.Status200OK, contentType: "text/csv")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        v1.MapPost($"/{route}/csv", async (
                TCsv csv, IUnitOfWork<ProcurementDbContext> unitOfWork, IFormFile file, CancellationToken cancellationToken,
                [Description("true runs the import in full and rolls it back: the rows and errors are reported, nothing is written.")] bool dryRun = false) =>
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

                return (await ImportAsync(csv, unitOfWork, text, dryRun, cancellationToken).ConfigureAwait(false)).ToHttpResult();
            })
            .RequireAuthorization(Permissions.Procurement.Supplier.Edit)
            .RequireRateLimiting(CatalogCsvEndpoints.RateLimitPolicy)
            .WithMetadata(new RequestSizeLimitAttribute(CatalogLimits.MaxCsvBytes + (64 * 1024)))
            .DisableAntiforgery()
            .WithTags("Suppliers")
            .WithName($"Import{name}")
            .WithSummary($"Imports {what} from CSV, or previews the import.")
            .WithDescription(
                "Multipart form with file: UTF-8 CSV, comma or semicolon separated, header in any order. Row errors name the line, the column and the rule "
                + "(REQUIRED, UNKNOWN_REF, ARCHIVED, INVALID, DUPLICATE, RULE). If more than 5 % of the rows have errors nothing is written (200, applied false). "
                + "With dryRun=true the import runs in full and is rolled back. At most 10 MB, 50,000 rows and 5 imports a minute. Permission "
                + $"Procurement.Supplier.Edit; the database checks the same rules. {rules}")
            .Produces<CatalogImportResult>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status429TooManyRequests)
            .WithResponseExample(StatusCodes.Status200OK, new CatalogImportResult(true, false, 12, 9, 1, 1,
                [new CatalogImportError(7, OemPartNumber, "UNKNOWN_REF", "There is no part 0011-2233 of brand CLAAS (or it has not reached Procurement yet).")]));
    }

    private static IResult File(string text, string name) => Results.File(Encoding.UTF8.GetBytes(text), "text/csv; charset=utf-8", name);
}
