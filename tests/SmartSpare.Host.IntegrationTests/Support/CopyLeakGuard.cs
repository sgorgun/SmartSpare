using System.Globalization;
using Npgsql;

namespace SmartSpare.Host.IntegrationTests.Support;

/// <summary>
/// The leak guard of STAGE_8_PLAN 12.1 F6: after every test of the shared database has run, no module's copy may hold a row
/// whose source record is gone, and no outbox may still hold an undelivered catalogue event for one. A test that deletes its
/// warehouse, part, brand or employee must remove it from every copy (and its unsent events), or a later test sees it, which
/// is how the form test counted 8 hubs. The copies are found in the catalogue (every <c>*_snapshot</c> or <c>*_copy</c> table
/// keyed by one of the source ids), so a new copy is guarded without changing this class.
/// </summary>
internal static class CopyLeakGuard
{
    /// <summary>The source of each copied id: the table and the event that carries it (its list property and id property).</summary>
    private static readonly (string Column, string Source, string Event, string List, string Id, string Cast)[] Sources =
    [
        ("warehouse_id", "inventory.warehouse", "WarehouseCatalogChanged", "warehouses", "warehouseId", "smallint"),
        ("part_id", "catalog.part", "PartCatalogChanged", "parts", "partId", "bigint"),
        ("brand_id", "catalog.brand", "BrandCatalogChanged", "brands", "brandId", "smallint"),
        ("employee_id", "iam.employee", "EmployeeDirectoryChanged", "employees", "employeeId", "uuid"),
    ];

    private const string CopiesSql =
        """
        SELECT n.nspname || '.' || c.relname AS copy, a.attname AS column_name
        FROM pg_constraint k
        JOIN pg_class c ON c.oid = k.conrelid
        JOIN pg_namespace n ON n.oid = c.relnamespace
        JOIN pg_attribute a ON a.attrelid = c.oid AND a.attnum = k.conkey[1]
        WHERE k.contype = 'p' AND cardinality(k.conkey) = 1
          AND (c.relname LIKE '%\_snapshot' OR c.relname LIKE '%\_copy')
          AND a.attname IN ('warehouse_id', 'part_id', 'brand_id', 'employee_id')
        ORDER BY 1
        """;

    /// <summary>Every leak as "table: n row(s) ...", empty when there is none.</summary>
    public static async Task<IReadOnlyList<string>> FindAsync(string connectionString, CancellationToken cancellationToken)
    {
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var copies = new List<(string Copy, string Column)>();
        await using (var command = new NpgsqlCommand(CopiesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                copies.Add((reader.GetString(0), reader.GetString(1)));
            }
        }

        var leaks = new List<string>();
        foreach (var (copy, column) in copies)
        {
            var source = Sources.Single(s => s.Column == column);
            var orphans = await CountAsync(connection,
                $"SELECT count(*) FROM {copy} x WHERE NOT EXISTS (SELECT 1 FROM {source.Source} s WHERE s.id = x.{column})", cancellationToken);
            if (orphans > 0)
            {
                // A few of the rows, so the message names the test that left them (its tag is in the codes and numbers).
                await using var sample = new NpgsqlCommand(
                    $"SELECT left(row_to_json(x)::text, 220) FROM {copy} x WHERE NOT EXISTS (SELECT 1 FROM {source.Source} s WHERE s.id = x.{column}) ORDER BY 1 LIMIT 3",
                    connection);
                var rows = new List<string>();
                await using (var reader = await sample.ExecuteReaderAsync(cancellationToken))
                {
                    while (await reader.ReadAsync(cancellationToken))
                    {
                        rows.Add("    " + reader.GetString(0));
                    }
                }

                leaks.Add(string.Create(CultureInfo.InvariantCulture, $"{copy}: {orphans} row(s) whose {source.Source} record is gone, e.g.{Environment.NewLine}{string.Join(Environment.NewLine, rows)}"));
            }
        }

        foreach (var schema in await OutboxSchemasAsync(connection, cancellationToken))
        {
            foreach (var source in Sources)
            {
                var orphans = await CountAsync(connection,
                    $"""
                    SELECT count(*) FROM {schema}.outbox_message o
                    CROSS JOIN LATERAL jsonb_array_elements(
                        CASE WHEN jsonb_typeof(o.payload::jsonb -> '{source.List}') = 'array' THEN o.payload::jsonb -> '{source.List}' END) e
                    WHERE o.processed_at IS NULL AND o.type LIKE '%.{source.Event},%'
                      AND NOT EXISTS (SELECT 1 FROM {source.Source} s WHERE s.id = (e ->> '{source.Id}')::{source.Cast})
                    """,
                    cancellationToken);
                if (orphans > 0)
                {
                    leaks.Add(string.Create(CultureInfo.InvariantCulture, $"{schema}.outbox_message: {orphans} undelivered {source.Event} entr(ies) for a {source.Source} record that is gone"));
                }
            }
        }

        return leaks;
    }

    /// <summary>
    /// A test's cleanup, after its host has stopped: removes every undelivered event of any module that names one of the given
    /// ids (a later test's host would deliver it and recreate a copy), then every copy of those ids whose source record is gone,
    /// from every copy in the catalogue, so no cleanup has to list the copies (and miss one, as in F6).
    /// </summary>
    public static async Task RemoveCopiesAsync(string connectionString, string column, IReadOnlyCollection<long> ids, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(ids);
        var source = Sources.Single(s => s.Column == column && s.Cast != "uuid");
        await using var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        var copies = new List<string>();
        await using (var command = new NpgsqlCommand(CopiesSql, connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken))
        {
            while (await reader.ReadAsync(cancellationToken))
            {
                if (reader.GetString(1) == column)
                {
                    copies.Add(reader.GetString(0));
                }
            }
        }

        var key = source.Id;
        foreach (var schema in await OutboxSchemasAsync(connection, cancellationToken))
        {
            foreach (var id in ids)
            {
                await using var events = new NpgsqlCommand(
                    $"DELETE FROM {schema}.outbox_message WHERE processed_at IS NULL AND payload::text ~ @pattern", connection);
                // "partId": 902940057 followed by , } or ] (jsonb prints a space after the colon).
                events.Parameters.AddWithValue("pattern", string.Create(CultureInfo.InvariantCulture, $@"""{key}"":\s*{id}[,}}\]]"));
                await events.ExecuteNonQueryAsync(cancellationToken);
            }
        }

        foreach (var copy in copies)
        {
            await using var delete = new NpgsqlCommand(
                $"DELETE FROM {copy} x WHERE x.{column} = ANY (@ids) AND NOT EXISTS (SELECT 1 FROM {source.Source} s WHERE s.id = x.{column})", connection);
            delete.Parameters.AddWithValue("ids", ids.ToArray());
            await delete.ExecuteNonQueryAsync(cancellationToken);
        }
    }

    private static async Task<IReadOnlyList<string>> OutboxSchemasAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var schemas = new List<string>();
        await using var command = new NpgsqlCommand(
            "SELECT table_schema FROM information_schema.tables WHERE table_name = 'outbox_message' ORDER BY 1", connection);
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            schemas.Add(reader.GetString(0));
        }

        return schemas;
    }

    private static async Task<long> CountAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return (long)(await command.ExecuteScalarAsync(cancellationToken))!;
    }
}
