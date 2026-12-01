using System.Globalization;
using System.Text;
using Npgsql;

namespace SmartSpare.Infrastructure.Persistence;

/// <summary>
/// The psql subset the demo dataset (<c>db/testdata/T001__demo_dataset.sql</c>) uses, so the MigrationRunner can load it
/// without psql (its chiseled image has none; STAGE_7_PLAN 14.18): <c>\set name value</c>, <c>\if :{?name}</c> /
/// <c>\else</c> / <c>\endif</c>, a query ending in <c>\gset [prefix]</c>, and the variables <c>:name</c> and
/// <c>:'name'</c> outside quotes, dollar quotes and comments. Any other backslash command is refused rather than
/// guessed. CI loads T001 through this class and through real psql and requires the same result, so the two cannot drift
/// apart unnoticed.
/// </summary>
public static class PsqlScript
{
    /// <summary>One step of a script: SQL to run (with the prefix of a <c>\gset</c>, if any) or a meta-command.</summary>
#pragma warning disable S2094 // The root of a closed set of steps; it carries nothing itself.
    public abstract record Step;
#pragma warning restore S2094

    /// <summary>A SQL statement; <paramref name="Gset"/> when a <c>\gset</c> ends it, with its variable prefix ("" for none).</summary>
    public sealed record Sql(string Text, bool Gset = false, string GsetPrefix = "") : Step;

    public sealed record Set(string Name, string Value) : Step;

    public sealed record If(string DefinedVariable) : Step;

    public sealed record Else : Step;

    public sealed record EndIf : Step;

    /// <summary>
    /// Splits a script into steps. SQL is split at semicolons outside quotes, dollar quotes and comments; a meta-command
    /// starts a line (after spaces), except <c>\gset</c>, which ends the statement before it.
    /// </summary>
    public static IReadOnlyList<Step> Parse(string script)
    {
        ArgumentNullException.ThrowIfNull(script);
        var steps = new List<Step>();
        var sql = new StringBuilder();
        var i = 0;
        var atLineStart = true;
        while (i < script.Length)
        {
            var c = script[i];
            if (atLineStart && IsMetaLine(script, i, out var metaStart))
            {
                var end = script.IndexOf('\n', metaStart);
                var line = (end < 0 ? script[metaStart..] : script[metaStart..end]).TrimEnd('\r', ' ', '\t');
                FlushIfBlank(sql);
                steps.Add(ParseMeta(line));
                i = end < 0 ? script.Length : end + 1;
                continue;
            }

            if (c == '\\' && script.AsSpan(i).StartsWith("\\gset", StringComparison.Ordinal))
            {
                var end = script.IndexOf('\n', i);
                var rest = (end < 0 ? script[(i + 5)..] : script[(i + 5)..end]).Trim();
                steps.Add(new Sql(sql.ToString().Trim(), Gset: true, GsetPrefix: rest));
                sql.Clear();
                i = end < 0 ? script.Length : end + 1;
                atLineStart = true;
                continue;
            }

            if (c == '-' && Next(script, i) == '-')
            {
                var end = script.IndexOf('\n', i);
                i = end < 0 ? script.Length : end;
                continue;
            }

            if (c == '/' && Next(script, i) == '*')
            {
                var end = script.IndexOf("*/", i + 2, StringComparison.Ordinal);
                i = end < 0 ? script.Length : end + 2;
                continue;
            }

            if (c is '\'' or '"')
            {
                var end = QuotedEnd(script, i, c);
                sql.Append(script, i, end - i);
                i = end;
                atLineStart = false;
                continue;
            }

            if (c == '$' && DollarTag(script, i) is { } tag)
            {
                var close = script.IndexOf(tag, i + tag.Length, StringComparison.Ordinal);
                var end = close < 0 ? script.Length : close + tag.Length;
                sql.Append(script, i, end - i);
                i = end;
                atLineStart = false;
                continue;
            }

            if (c == ';')
            {
                sql.Append(';');
                AddSql(steps, sql);
                i++;
                atLineStart = false;
                continue;
            }

            sql.Append(c);
            atLineStart = c == '\n' || (atLineStart && c is ' ' or '\t' or '\r');
            i++;
        }

        AddSql(steps, sql);
        return steps;
    }

    /// <summary>
    /// Replaces <c>:name</c> and <c>:'name'</c> outside quotes, dollar quotes and comments, as psql does; <c>::</c> casts,
    /// <c>:=</c> and names psql has no value for are left alone (psql does the same).
    /// </summary>
    public static string Interpolate(string sql, IReadOnlyDictionary<string, string> variables)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(variables);
        var result = new StringBuilder(sql.Length);
        var i = 0;
        while (i < sql.Length)
        {
            var c = sql[i];
            if (c is '\'' or '"')
            {
                var end = QuotedEnd(sql, i, c);
                result.Append(sql, i, end - i);
                i = end;
                continue;
            }

            if (c == '$' && DollarTag(sql, i) is { } tag)
            {
                var close = sql.IndexOf(tag, i + tag.Length, StringComparison.Ordinal);
                var end = close < 0 ? sql.Length : close + tag.Length;
                result.Append(sql, i, end - i);
                i = end;
                continue;
            }

            if (c == ':' && Next(sql, i) == ':')
            {
                result.Append("::");
                i += 2;
                continue;
            }

            if (c == ':' && Next(sql, i) == '\'')
            {
                var close = sql.IndexOf('\'', i + 2);
                var name = close < 0 ? null : sql[(i + 2)..close];
                if (name is not null && variables.TryGetValue(name, out var quoted))
                {
                    result.Append('\'').Append(quoted.Replace("'", "''", StringComparison.Ordinal)).Append('\'');
                    i = close + 1;
                    continue;
                }
            }

            if (c == ':' && Next(sql, i) is { } first && IsNameStart(first) && (i == 0 || sql[i - 1] != ':'))
            {
                var end = i + 1;
                while (end < sql.Length && IsNamePart(sql[end]))
                {
                    end++;
                }

                if (variables.TryGetValue(sql[(i + 1)..end], out var raw))
                {
                    result.Append(raw);
                    i = end;
                    continue;
                }
            }

            result.Append(c);
            i++;
        }

        return result.ToString();
    }

    private static void AddSql(List<Step> steps, StringBuilder sql)
    {
        var text = sql.ToString().Trim();
        if (text.Length > 0 && text != ";")
        {
            steps.Add(new Sql(text));
        }

        sql.Clear();
    }

    private static void FlushIfBlank(StringBuilder sql)
    {
        if (sql.ToString().Trim().Length > 0)
        {
            throw new FormatException($"A psql meta-command interrupts an unfinished SQL statement: {sql.ToString().Trim()[..Math.Min(60, sql.ToString().Trim().Length)]}");
        }

        sql.Clear();
    }

    private static Step ParseMeta(string line)
    {
        var parts = line.Split((char[]?)null, 3, StringSplitOptions.RemoveEmptyEntries);
        return parts[0] switch
        {
            "\\set" when parts.Length == 3 => new Set(parts[1], parts[2]),
            "\\if" when parts.Length == 2 && parts[1].StartsWith(":{?", StringComparison.Ordinal) && parts[1].EndsWith('}') => new If(parts[1][3..^1]),
            "\\else" when parts.Length == 1 => new Else(),
            "\\endif" when parts.Length == 1 => new EndIf(),
            _ => throw new FormatException($"Unsupported psql meta-command: {line}"),
        };
    }

    private static bool IsMetaLine(string text, int i, out int start)
    {
        start = i;
        while (start < text.Length && text[start] is ' ' or '\t')
        {
            start++;
        }

        return start < text.Length && text[start] == '\\' && !text.AsSpan(start).StartsWith("\\gset", StringComparison.Ordinal);
    }

    private static char? Next(string text, int i) => i + 1 < text.Length ? text[i + 1] : null;

    /// <summary>The index after a quoted run starting at <paramref name="i"/>; a doubled quote stays inside it.</summary>
    private static int QuotedEnd(string text, int i, char quote)
    {
        var j = i + 1;
        while (j < text.Length)
        {
            if (text[j] == quote)
            {
                if (j + 1 < text.Length && text[j + 1] == quote)
                {
                    j += 2;
                    continue;
                }

                return j + 1;
            }

            j++;
        }

        return text.Length;
    }

    /// <summary>A dollar-quote tag (<c>$$</c> or <c>$name$</c>) starting at <paramref name="i"/>, or null.</summary>
    private static string? DollarTag(string text, int i)
    {
        var j = i + 1;
        while (j < text.Length && (char.IsLetterOrDigit(text[j]) || text[j] == '_'))
        {
            j++;
        }

        // A positional parameter ($1) is not a tag.
        return j < text.Length && text[j] == '$' && (j == i + 1 || !char.IsDigit(text[i + 1])) ? text[i..(j + 1)] : null;
    }

    private static bool IsNameStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool IsNamePart(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    /// <summary>The text psql shows for a value it puts into a variable (<c>\gset</c>): invariant, booleans as t/f.</summary>
    public static string ValueText(object? value) => value switch
    {
        null or DBNull => string.Empty,
        bool b => b ? "t" : "f",
        DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm:ss.FFFFFF", CultureInfo.InvariantCulture),
        Array => throw new NotSupportedException("A \\gset of an array is not supported; the demo dataset does not need it."),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>
    /// Runs a script on one open connection, as <c>psql -v ON_ERROR_STOP=1</c> does: the first error stops it (the
    /// exception names the statement), a <c>\gset</c> needs exactly one row, and <paramref name="variables"/> holds the
    /// <c>-v</c> values (e.g. <c>parts</c>) and receives every <c>\set</c> and <c>\gset</c>.
    /// </summary>
    public static async Task RunAsync(NpgsqlConnection connection, string script, IDictionary<string, string> variables, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(variables);
        var outer = new Stack<bool>();
        var running = true;
        foreach (var step in Parse(script))
        {
            switch (step)
            {
                case If condition:
                    outer.Push(running);
                    running = running && variables.ContainsKey(condition.DefinedVariable);
                    continue;
                case Else:
                    running = outer.Count > 0 ? outer.Peek() && !running : throw new FormatException("\\else without \\if.");
                    continue;
                case EndIf:
                    running = outer.Count > 0 ? outer.Pop() : throw new FormatException("\\endif without \\if.");
                    continue;
                case Set set when running:
                    variables[set.Name] = set.Value;
                    continue;
                case Sql sql when running:
                    await RunSqlAsync(connection, sql, variables, cancellationToken).ConfigureAwait(false);
                    continue;
            }
        }

        if (outer.Count > 0)
        {
            throw new FormatException("\\if without \\endif.");
        }
    }

    private static async Task RunSqlAsync(NpgsqlConnection connection, Sql step, IDictionary<string, string> variables, CancellationToken cancellationToken)
    {
        var text = Interpolate(step.Text, new Dictionary<string, string>(variables, StringComparer.Ordinal));
#pragma warning disable CA2100 // A trusted script of this repository (the demo dataset), run by the demo refresh only.
        var command = new NpgsqlCommand(text, connection) { CommandTimeout = 0 };
#pragma warning restore CA2100
        await using (command.ConfigureAwait(false))
        {
            try
            {
                if (!step.Gset)
                {
                    await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
                    return;
                }

                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    if (!await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        throw new InvalidOperationException($"No rows returned for \\gset: {Excerpt(text)}");
                    }

                    var values = Enumerable.Range(0, reader.FieldCount).Select(i => (reader.GetName(i), ValueText(reader.GetValue(i)))).ToList();
                    if (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
                    {
                        throw new InvalidOperationException($"More than one row returned for \\gset: {Excerpt(text)}");
                    }

                    foreach (var (name, value) in values)
                    {
                        variables[step.GsetPrefix + name] = value;
                    }
                }
            }
            catch (PostgresException ex)
            {
                throw new InvalidOperationException($"The script stopped at: {Excerpt(text)} ({ex.SqlState}: {ex.MessageText})", ex);
            }
        }
    }

    private static string Excerpt(string sql) => sql.Length <= 200 ? sql : string.Concat(sql.AsSpan(0, 200), "…");
}
