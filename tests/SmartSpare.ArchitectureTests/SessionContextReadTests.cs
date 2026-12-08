using System.Text.RegularExpressions;

namespace SmartSpare.ArchitectureTests;

/// <summary>
/// STAGE_9_PLAN 8, R1 and R3: the session context (user, roles, permissions, hubs, brands) reaches PostgreSQL only when a
/// transaction starts (<c>SessionContextInterceptor</c>, transaction-local by design so a pooled connection never carries
/// it). Commands, consumers and jobs run in one; a query handler does not, unless it opens one. A query that reads a SQL
/// object depending on that context outside a transaction is refused (SS301, a 500) or silently reads an empty context.
/// This test derives the context-dependent objects from <c>db/sql/</c>: every function or view reading an <c>app.*</c>
/// setting, a <c>util.current_*</c> value or a <c>util.require_*</c> check, and every object built on one. It fails when
/// a file with a query handler runs SQL naming one of them and opens no transaction.
/// </summary>
public sealed partial class SessionContextReadTests
{
    private static readonly Lazy<IReadOnlySet<string>> Dependent = new(ReadDependentObjects);

    [Fact]
    public void The_dependent_objects_include_the_reporting_readers_functions()
    {
        // A guard against a vacuous scan: the two functions R1 was about must be found.
        Dependent.Value.ShouldContain("mart.kpi_dashboard");
        Dependent.Value.ShouldContain("mart.audit_ledger");
        Dependent.Value.ShouldNotContain("iam.v_app_user_masked", "it masks for everyone and reads no session setting");
    }

    [Fact]
    public void A_query_handler_reading_session_dependent_sql_opens_a_transaction()
    {
        var offenders = new List<string>();
        foreach (var file in QueryHandlerFiles())
        {
            var text = File.ReadAllText(file);
            var named = Dependent.Value.Where(o => Regex.IsMatch(text, @"\b" + Regex.Escape(o) + @"\b", RegexOptions.IgnoreCase)).ToList();
            if (named.Count > 0 && !text.Contains("BeginTransactionAsync", StringComparison.Ordinal))
            {
                offenders.Add($"{Path.GetRelativePath(Solution.RootDirectory, file)} reads {string.Join(", ", named)} outside a transaction");
            }
        }

        offenders.ShouldBeEmpty(
            "the session context reaches PostgreSQL only inside a transaction: read in a short rolled-back transaction under the "
            + "execution strategy, as KpiDashboardQueryHandler does (STAGE_9_PLAN 8, R1)");
    }

    private static IEnumerable<string> QueryHandlerFiles() =>
        Directory.EnumerateFiles(Path.Combine(Solution.RootDirectory, "src", "Modules"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Replace('\\', '/').Contains("/Migrations/", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f) is var text && text.Contains("IQueryHandler<", StringComparison.Ordinal) && RunsSql().IsMatch(text))
            .Order(StringComparer.Ordinal);

    /// <summary>The functions and views of db/sql (their latest definition) that depend on the session context, transitively.</summary>
    private static HashSet<string> ReadDependentObjects()
    {
        var bodies = new Dictionary<string, string>(StringComparer.Ordinal);
        var files = Directory.EnumerateFiles(Path.Combine(Solution.RootDirectory, "db", "sql"), "*.sql", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var text = File.ReadAllText(file);
            foreach (Match create in CreateObject().Matches(text))
            {
                bodies[create.Groups["name"].Value.ToLowerInvariant()] = Body(text, create);
            }
        }

        var dependent = bodies.Where(b => !b.Key.StartsWith("util.", StringComparison.Ordinal) && ReadsSession().IsMatch(b.Value))
            .Select(b => b.Key).ToHashSet(StringComparer.Ordinal);
        bool grew;
        do
        {
            grew = false;
            foreach (var (name, body) in bodies)
            {
                if (!name.StartsWith("util.", StringComparison.Ordinal) && !dependent.Contains(name)
                    && dependent.Any(d => Regex.IsMatch(body, @"\b" + Regex.Escape(d) + @"\b", RegexOptions.IgnoreCase)))
                {
                    dependent.Add(name);
                    grew = true;
                }
            }
        }
        while (grew);

        return dependent;
    }

    /// <summary>A function's body is its dollar-quoted text; a view's runs to the first statement end.</summary>
    private static string Body(string text, Match create)
    {
        var from = create.Index + create.Length;
        if (create.Groups["kind"].Value.Equals("FUNCTION", StringComparison.OrdinalIgnoreCase)
            && DollarTag().Match(text, from) is { Success: true } open)
        {
            var close = text.IndexOf(open.Value, open.Index + open.Length, StringComparison.Ordinal);
            return close < 0 ? text[from..] : text[from..close];
        }

        var end = StatementEnd().Match(text, from);
        return end.Success ? text[from..end.Index] : text[from..];
    }

    [GeneratedRegex(@"CREATE\s+(?:OR\s+REPLACE\s+)?(?<kind>FUNCTION|VIEW|MATERIALIZED\s+VIEW)\s+(?<name>[a-z_]+\.[a-z_0-9]+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateObject();

    [GeneratedRegex(@"current_setting\(\s*'app\.|util\.current_(app_user|app_roles|app_permissions|brand_ids|warehouse_ids|home_warehouse_id)|util\.require_(permission|any_permission|app_user|brand_scope|hub)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ReadsSession();

    /// <summary>Where SQL runs: raw SQL through EF or ADO.NET (a file that only names a function in its docs does not).</summary>
    [GeneratedRegex(@"\b(SqlQueryRaw|SqlQuery|FromSqlRaw|FromSqlInterpolated|FromSql|ExecuteSqlRaw(Async)?|ExecuteSqlInterpolated(Async)?|ExecuteSql(Async)?|CreateCommand)\b")]
    private static partial Regex RunsSql();

    [GeneratedRegex(@"\$[a-z_]*\$", RegexOptions.IgnoreCase)]
    private static partial Regex DollarTag();

    [GeneratedRegex(@";\s*(\r?\n|$)")]
    private static partial Regex StatementEnd();
}
