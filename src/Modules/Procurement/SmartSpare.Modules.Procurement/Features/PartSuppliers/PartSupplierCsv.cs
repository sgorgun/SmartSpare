using System.Globalization;
using Microsoft.EntityFrameworkCore;
using SmartSpare.ApiContracts.MasterData;
using SmartSpare.Infrastructure.Csv;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Procurement.Domain.Suppliers;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Procurement.Features.Csv;
using SmartSpare.Modules.Procurement.Features.LeadTimes;
using SmartSpare.Modules.Procurement.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Features.PartSuppliers;

/// <summary>
/// The CSV of part suppliers (PR 7k3b, ADR 0030 decision 3): one row per supplier and part, by supplier code and by
/// brand and OEM number. A row creates the part supplier or changes its conditions; <c>primary</c> is authoritative, so
/// true makes it the part's primary supplier (the previous one is demoted) and false demotes it. An import never archives
/// or restores (that is done on the screen), and an archived part supplier in the file is an error.
/// </summary>
internal sealed class PartSupplierCsv(ProcurementDbContext db, IUnitOfWork<ProcurementDbContext> unitOfWork, TimeProvider clock) : IProcurementCsv
{
    public const string SupplierPartNumber = "supplier_part_number";
    public const string Moq = "moq";
    public const string PackSize = "pack_size";
    public const string LeadTimeDays = "lead_time_days";
    public const string Primary = "primary";

    public IReadOnlyList<string> Columns { get; } =
        [ProcurementCsv.SupplierCode, ProcurementCsv.BrandCode, ProcurementCsv.OemPartNumber, Moq, PackSize, LeadTimeDays, Primary];

    public IReadOnlyList<string> Optional { get; } = [SupplierPartNumber];

    private IReadOnlyList<string> AllColumns => [.. Columns, .. Optional];

    public string Template() => CsvFile.Write(AllColumns, [["CLAAS-PL", "CLAAS", "0011-2233", "10", "5", "28", "true", "CPL-0011-2233"]]);

    public async Task<string> ExportAsync(CancellationToken cancellationToken)
    {
        var rows = await (from sp in db.Set<SupplierPart>().AsNoTracking()
                          join s in db.Set<Supplier>() on sp.SupplierId equals s.Id
                          join p in db.Set<PartSnapshot>() on sp.PartId equals p.PartId
                          where !sp.IsArchived
                          select new { s.Code, p.BrandCode, p.OemPartNumber, sp.Moq, sp.PackSize, sp.LeadTimeDays, sp.IsPrimary, sp.SupplierPartNumber })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return CsvFile.Write(AllColumns, rows
            .OrderBy(r => r.Code, StringComparer.Ordinal).ThenBy(r => r.BrandCode, StringComparer.Ordinal).ThenBy(r => r.OemPartNumber, StringComparer.Ordinal)
            .Select(r => (IReadOnlyList<string?>)
            [
                r.Code, r.BrandCode, r.OemPartNumber, Number(r.Moq), Number(r.PackSize), r.LeadTimeDays.ToString(CultureInfo.InvariantCulture),
                r.IsPrimary ? "true" : "false", r.SupplierPartNumber,
            ]));
    }

    public async Task<CatalogImportResult> UpsertAsync(CsvFile.Parsed file, CancellationToken cancellationToken)
    {
        var suppliers = await ProcurementCsv.SuppliersAsync(db, cancellationToken).ConfigureAwait(false);
        var parts = await ProcurementCsv.PartsAsync(db, cancellationToken).ConfigureAwait(false);
        var existing = await db.Set<SupplierPart>().ToListAsync(cancellationToken).ConfigureAwait(false);
        var prices = await db.Set<SupplierPrice>().AsNoTracking().ToListAsync(cancellationToken).ConfigureAwait(false);
        var today = DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);
        var check = Check(file, suppliers, parts, existing);
        db.AddRange(check.Created);

        // One active primary per part at any moment: the first save holds the demotions, the second the promotions.
        return await ProcurementCsv.FinishAsync(unitOfWork, file, check.Errors, (check.Created.Count, check.Updated, check.Unchanged), () =>
        {
            foreach (var sp in check.Promoted)
            {
                sp.MakePrimary();
            }

            // Forecasting learns the primary supplier and lead time of every part the import touched (ADR 0030 decision 4).
            LeadTimePublication.QueuePrimaries(unitOfWork, LeadTimePublication.Snapshots(check.TouchedParts, existing.Concat(check.Created), prices, today));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Checks every row against the loaded suppliers, parts and part suppliers, without the database: changes the tracked
    /// part suppliers, demotes the other primaries of promoted parts, and returns the new rows and the rows to promote in
    /// the second save.
    /// </summary>
    public static PartSupplierImport Check(
        CsvFile.Parsed file, IReadOnlyDictionary<string, Supplier> suppliers, IReadOnlyDictionary<(string Brand, string Oem), PartSnapshot> parts,
        IReadOnlyCollection<SupplierPart> existingRows)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(existingRows);
        var existing = existingRows.ToDictionary(sp => (sp.SupplierId, sp.PartId));
        var seen = new Dictionary<(int, long), int>();
        var primaryOf = new Dictionary<long, int>();
        var promoted = new List<SupplierPart>();
        var newRows = new List<SupplierPart>();
        var touched = new HashSet<long>();
        var errors = new List<CatalogImportError>();
        int updated = 0, unchanged = 0;

        foreach (var (line, values) in file.Rows)
        {
            var row = new CsvRow(line, file.Columns, values);
            var supplier = ProcurementCsv.Supplier(row, suppliers);
            var part = ProcurementCsv.Part(row, parts);
            var leadTime = row.Number(LeadTimeDays);
            var terms = new SupplyTerms(
                file.Columns.Contains(SupplierPartNumber) ? row.Text(SupplierPartNumber) : null, row.Number(Moq) ?? 0, row.Number(PackSize) ?? 0,
                leadTime is >= short.MinValue and <= short.MaxValue && leadTime == decimal.Truncate(leadTime.Value) ? (short)leadTime.Value : (short)0);
            var primary = row.Bool(Primary);
            if (row.Errors.Count > 0 || supplier is null || part is null)
            {
                errors.AddRange(row.Errors);
                continue;
            }

            var key = (supplier.Id, part.PartId);
            if (seen.TryGetValue(key, out var first))
            {
                errors.Add(new CatalogImportError(line, ProcurementCsv.OemPartNumber, "DUPLICATE", $"This supplier and part are already on line {first}."));
                continue;
            }

            seen[key] = line;
            if (primary && primaryOf.TryGetValue(part.PartId, out var otherLine))
            {
                errors.Add(new CatalogImportError(line, Primary, "DUPLICATE", $"The part already gets a primary supplier on line {otherLine}; a part has one."));
                continue;
            }

            if (existing.TryGetValue(key, out var current))
            {
                if (current.IsArchived)
                {
                    errors.Add(new CatalogImportError(line, ProcurementCsv.SupplierCode, "ARCHIVED", "This part supplier is archived; restore it on the screen first."));
                    continue;
                }

                var changed = current.Change(terms);
                if (changed.IsFailure)
                {
                    errors.Add(new CatalogImportError(line, Column(changed.Error), "INVALID", changed.Error.Description));
                    continue;
                }

                var primaryChanged = primary ? !current.IsPrimary : current.Demote();
                if (primary)
                {
                    primaryOf[part.PartId] = line;
                    if (primaryChanged)
                    {
                        promoted.Add(current);   // made primary in the second pass, after the previous primary is demoted
                    }
                }

                if (changed.Value || primaryChanged)
                {
                    updated++;
                    touched.Add(part.PartId);
                }
                else
                {
                    unchanged++;
                }

                continue;
            }

            var candidate = SupplierPart.Create(supplier.Id, part.PartId, terms);
            if (candidate.IsFailure)
            {
                errors.Add(new CatalogImportError(line, Column(candidate.Error), "INVALID", candidate.Error.Description));
                continue;
            }

            if (primary)
            {
                primaryOf[part.PartId] = line;
                promoted.Add(candidate.Value);
            }

            newRows.Add(candidate.Value);
            touched.Add(part.PartId);
        }

        // One active primary per part at any moment: the first save demotes every other primary of a promoted part, the
        // second promotes.
        var promotedParts = promoted.Select(sp => sp.PartId).ToHashSet();
        foreach (var other in existing.Values.Where(sp => sp.IsPrimary && promotedParts.Contains(sp.PartId) && !promoted.Contains(sp)))
        {
            other.Demote();
        }

        return new PartSupplierImport(errors, newRows, promoted, updated, unchanged, [.. touched.Order()]);
    }

    private static string Column(SmartSpare.SharedKernel.Error error) => error.Code switch
    {
        "Procurement.InvalidLeadTime" => LeadTimeDays,
        "Procurement.InvalidSupplierPartNumber" => SupplierPartNumber,
        _ => Moq,
    };

    private static string Number(decimal value) => value.ToString("0.###", CultureInfo.InvariantCulture);
}

/// <summary>What a part-supplier import does: row errors, new part suppliers, the ones to promote in the second save, and the counts.</summary>
internal sealed record PartSupplierImport(
    List<CatalogImportError> Errors, List<SupplierPart> Created, List<SupplierPart> Promoted, int Updated, int Unchanged, IReadOnlyList<long> TouchedParts);
