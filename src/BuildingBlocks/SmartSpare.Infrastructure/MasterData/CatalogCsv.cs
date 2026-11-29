using System.Globalization;
using SmartSpare.ApiContracts.MasterData;

namespace SmartSpare.Infrastructure.MasterData;

/// <summary>
/// How a catalogue reads and writes CSV (STAGE_7_PLAN 2.6). The first column is always <c>code</c>, the business key the
/// import upserts by; references to other catalogues are codes too (brand <c>CLAAS</c>, unit <c>PCS</c>). The import
/// validates each row with the catalogue's API validator, so a row passes exactly when the same create or update over
/// the API would.
/// </summary>
public sealed record CatalogCsv<TDto, TWrite>
    where TWrite : ICatalogWrite
{
    /// <summary>Column names in file order, lower snake_case; the first is <c>code</c>.</summary>
    public required IReadOnlyList<string> Columns { get; init; }

    /// <summary>A record as an export row, in <see cref="Columns"/> order; or <see cref="ToRowWithReferences"/>.</summary>
    public Func<TDto, IReadOnlyList<string?>>? ToRow { get; init; }

    /// <summary>A row as a write; value errors are recorded on the row (<see cref="CsvRow.Errors"/>); or <see cref="FromRowWithReferences"/>.</summary>
    public Func<CsvRow, TWrite>? FromRow { get; init; }

    /// <summary>
    /// Reference sets (code ↔ id) that rows resolve codes with, loaded once per export or import, so a file names other
    /// records by their codes (customers: the hub code, PR 7l1c). None: the rows need none.
    /// </summary>
    public Func<IServiceProvider, CancellationToken, Task<CsvReferences>>? LoadReferences { get; init; }

    /// <summary>A record as an export row, with the reference sets.</summary>
    public Func<TDto, CsvReferences, IReadOnlyList<string?>>? ToRowWithReferences { get; init; }

    /// <summary>A row as a write, with the reference sets.</summary>
    public Func<CsvRow, CsvReferences, TWrite>? FromRowWithReferences { get; init; }

    internal IReadOnlyList<string?> Write(TDto item, CsvReferences references) =>
        ToRowWithReferences?.Invoke(item, references)
        ?? (ToRow ?? throw new InvalidOperationException("A catalogue CSV needs ToRow or ToRowWithReferences."))(item);

    internal TWrite Read(CsvRow row, CsvReferences references) =>
        FromRowWithReferences is { } read
            ? read(row, references)
            : (FromRow ?? throw new InvalidOperationException("A catalogue CSV needs FromRow or FromRowWithReferences."))(row);

    /// <summary>The example row of the template.</summary>
    public required IReadOnlyList<string?> ExampleRow { get; init; }
}

/// <summary>One data row of an import with typed readers; a value that cannot be read records an error and gives a default.</summary>
public sealed class CsvRow(int line, IReadOnlyList<string> columns, IReadOnlyList<string?> values)
{
    private readonly List<CatalogImportError> _errors = [];

    public int Line { get; } = line;

    public IReadOnlyList<CatalogImportError> Errors => _errors;

    /// <summary>The trimmed text of <paramref name="column"/>, or <see langword="null"/> if empty.</summary>
    public string? Text(string column)
    {
        var index = IndexOf(column);
        return values[index]?.Trim() is { Length: > 0 } text ? text : null;
    }

    /// <summary><c>true</c>/<c>false</c>, <c>yes</c>/<c>no</c> or <c>1</c>/<c>0</c>; empty is <paramref name="empty"/>.</summary>
    public bool Bool(string column, bool empty = false)
    {
        switch (Text(column)?.ToLowerInvariant())
        {
            case null:
                return empty;
            case "true" or "yes" or "1":
                return true;
            case "false" or "no" or "0":
                return false;
            default:
                Invalid(column, "must be true or false");
                return empty;
        }
    }

    /// <summary>A decimal with a point or a comma as the decimal separator; empty is <see langword="null"/>.</summary>
    public decimal? Number(string column)
    {
        if (Text(column) is not { } text)
        {
            return null;
        }

        if (decimal.TryParse(text.Replace(',', '.'), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        Invalid(column, "must be a number");
        return null;
    }

    /// <summary>Records an error of this row.</summary>
    public void Error(string? column, string code, string message) => _errors.Add(new CatalogImportError(Line, column, code, message));

    private void Invalid(string column, string what) => Error(column, "INVALID", $"'{column}' {what}.");

    private int IndexOf(string column)
    {
        for (var i = 0; i < columns.Count; i++)
        {
            if (string.Equals(columns[i], column, StringComparison.Ordinal))
            {
                return i;
            }
        }

        throw new ArgumentException($"The catalogue has no CSV column '{column}'.", nameof(column));
    }
}

/// <summary>Named code ↔ id sets that a catalogue's CSV resolves references with (e.g. <c>hub</c>: KLP ↔ 3).</summary>
public sealed class CsvReferences
{
    private readonly Dictionary<string, IReadOnlyDictionary<string, long>> _ids = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IReadOnlyDictionary<long, string>> _codes = new(StringComparer.Ordinal);

    public static CsvReferences Empty { get; } = new();

    /// <summary>Adds the set <paramref name="name"/> from code → id pairs; codes compare case-insensitively.</summary>
    public CsvReferences With(string name, IEnumerable<KeyValuePair<string, long>> pairs)
    {
        ArgumentNullException.ThrowIfNull(pairs);
        var list = pairs.ToList();
        _ids[name] = list.ToDictionary(p => p.Key, p => p.Value, StringComparer.OrdinalIgnoreCase);
        _codes[name] = list.ToDictionary(p => p.Value, p => p.Key);
        return this;
    }

    /// <summary>The id of <paramref name="code"/> in the set, or <see langword="null"/>.</summary>
    public long? Id(string name, string? code) =>
        code is not null && _ids.TryGetValue(name, out var set) && set.TryGetValue(code.Trim(), out var id) ? id : null;

    /// <summary>The code of <paramref name="id"/> in the set; the id itself while it is unknown.</summary>
    public string Code(string name, long id) =>
        _codes.TryGetValue(name, out var set) && set.TryGetValue(id, out var code) ? code : id.ToString(CultureInfo.InvariantCulture);

    /// <summary>
    /// The id the row's <paramref name="column"/> names in the set; an unknown or missing code records UNKNOWN_REF on the
    /// row and gives <see langword="null"/>.
    /// </summary>
    public long? Resolve(CsvRow row, string column, string name)
    {
        ArgumentNullException.ThrowIfNull(row);
        var code = row.Text(column);
        var id = Id(name, code);
        if (id is null)
        {
            row.Error(column, "UNKNOWN_REF", code is null ? $"'{column}' is required." : $"Unknown {column.Replace('_', ' ')} {code}.");
        }

        return id;
    }
}
