using System.Text.RegularExpressions;

namespace SmartSpare.ArchitectureTests;

/// <summary>
/// Drift guard of the requirements matrix (STAGE_7_PLAN 14.19 item 5), like the reference pages of docs/api:
/// <c>docs/requirements/TRACEABILITY.md</c> traces every requirement of <c>REQUIREMENTS.md</c> to code and tests.
/// <list type="bullet">
/// <item>Every requirement has exactly one row.</item>
/// <item>A built or partial requirement names code and tests; a partial or planned one names its issue; a documented one
/// (a statement checked by inspection, not by a test) names where it is shown.</item>
/// <item>Every code path, literal and test the matrix names still exists.</item>
/// <item>The summary table counts the rows.</item>
/// </list>
/// Tokens in the Code and Tests columns are written in backticks. A path from the repository root may carry
/// <c>#literal</c>, a text that must occur in the file (an SQL assertion's label, a function name). A test is written
/// <c>Class.Method</c>, declared in a file under <c>tests/</c>.
/// </summary>
public sealed partial class TraceabilityTests
{
    private static readonly string RequirementsDirectory = Path.Combine(Solution.RootDirectory, "docs", "requirements");

    private static readonly Lazy<string[]> TestSources = new(() =>
    [
        .. Directory.EnumerateFiles(Path.Combine(Solution.RootDirectory, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(File.ReadAllText),
    ]);

    [Fact]
    public void Every_requirement_has_exactly_one_row_in_the_matrix()
    {
        var required = RequirementId().Matches(Read("REQUIREMENTS.md")).Select(m => m.Groups["id"].Value).ToList();
        var traced = Matrix().Select(r => r.Id).ToList();

        required.Count.ShouldBeGreaterThan(50, "REQUIREMENTS.md lists the BA's and stage 7's requirements");
        required.GroupBy(i => i, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key)
            .ShouldBeEmpty("an id is defined once in REQUIREMENTS.md");
        traced.GroupBy(i => i, StringComparer.Ordinal).Where(g => g.Count() > 1).Select(g => g.Key)
            .ShouldBeEmpty("a requirement has one row in TRACEABILITY.md");
        required.Except(traced, StringComparer.Ordinal).ShouldBeEmpty("every requirement is traced");
        traced.Except(required, StringComparer.Ordinal).ShouldBeEmpty("the matrix traces only requirements of REQUIREMENTS.md");
    }

    [Fact]
    public void Built_requirements_name_code_and_tests_and_open_ones_their_issue()
    {
        var problems = new List<string>();
        foreach (var row in Matrix())
        {
            switch (row.Status)
            {
                case "built":
                    RequireCodeAndTests(row, problems);
                    break;
                case "partial":
                    RequireCodeAndTests(row, problems);
                    RequireIssue(row, problems);
                    break;
                case "planned":
                    RequireIssue(row, problems);
                    break;
                case "documented":
                    if (Tokens(row.Code).Count == 0)
                    {
                        problems.Add($"{row.Id}: 'documented' without the document or code that shows it");
                    }

                    break;
                case "won't":
                    break;
                default:
                    problems.Add($"{row.Id}: unknown status '{row.Status}' (built, partial, planned, documented, won't)");
                    break;
            }
        }

        problems.ShouldBeEmpty();
    }

    [Fact]
    public void Every_code_path_and_test_in_the_matrix_exists()
    {
        var problems = Matrix()
            .SelectMany(r => Tokens(r.Code).Concat(Tokens(r.Tests)).Select(t => (r.Id, Problem: Resolve(t))))
            .Where(x => x.Problem is not null)
            .Select(x => $"{x.Id}: {x.Problem}")
            .ToList();

        problems.ShouldBeEmpty("update TRACEABILITY.md when code or a test moves or is renamed");
    }

    [Fact]
    public void The_summary_counts_the_rows()
    {
        string[] statuses = ["built", "partial", "planned", "documented", "won't"];
        var stage7 = Matrix().ToLookup(r => r.Id.StartsWith("S7-", StringComparison.Ordinal));
        var text = Read("TRACEABILITY.md");

        text.ShouldContain("| | Built | Partial | Planned | Documented | Won't | Total |");
        foreach (var (name, rows) in new[] { ("BA requirements", stage7[false].ToList()), ("Stage 7 requirements", stage7[true].ToList()) })
        {
            var counts = statuses.Select(s => rows.Count(r => r.Status == s)).Append(rows.Count);
            text.ShouldContain($"\n| {name} | {string.Join(" | ", counts)} |\n", customMessage: $"the summary of {name} in TRACEABILITY.md is not that of its rows");
        }
    }

    [Fact]
    public void The_resolver_refuses_a_missing_path_literal_test_or_a_free_text_token()
    {
        Resolve("docs/requirements/REQUIREMENTS.md").ShouldBeNull();
        Resolve("README.md#SmartSpare").ShouldBeNull("a file at the repository root is a path too");
        Resolve("docs/requirements/REQUIREMENTS.md#Stage 7 requirements").ShouldBeNull();
        Resolve("docs/requirements/MISSING.md").ShouldNotBeNull();
        Resolve("docs/requirements/REQUIREMENTS.md#a literal that is not there").ShouldNotBeNull();
        Resolve($"{nameof(TraceabilityTests)}.{nameof(Every_requirement_has_exactly_one_row_in_the_matrix)}").ShouldBeNull();
        Resolve($"{nameof(TraceabilityTests)}.Missing_test").ShouldNotBeNull();
        Resolve("NoSuchTestClass.Every_requirement_has_exactly_one_row_in_the_matrix").ShouldNotBeNull();
        Resolve("fleet.v_customer").ShouldNotBeNull("a database object is named through the file that creates it");
    }

    private static void RequireCodeAndTests(MatrixRow row, List<string> problems)
    {
        if (Tokens(row.Code).Count == 0)
        {
            problems.Add($"{row.Id}: '{row.Status}' without code");
        }

        if (Tokens(row.Tests).Count == 0)
        {
            problems.Add($"{row.Id}: '{row.Status}' without a test");
        }
    }

    private static void RequireIssue(MatrixRow row, List<string> problems)
    {
        if (!IssueReference().IsMatch(row.Notes))
        {
            problems.Add($"{row.Id}: '{row.Status}' without an issue (#N) in Notes");
        }
    }

    /// <summary>Null when <paramref name="token"/> resolves, otherwise why it does not.</summary>
    private static string? Resolve(string token)
    {
        var hash = token.IndexOf('#', StringComparison.Ordinal);
        var path = hash < 0 ? token : token[..hash];
        var file = Path.Combine([Solution.RootDirectory, .. path.Split('/')]);
        if (path.Contains('/', StringComparison.Ordinal) || File.Exists(file))
        {
            if (!File.Exists(file))
            {
                return $"`{token}`: no file {path}";
            }

            return hash < 0 || File.ReadAllText(file).Contains(token[(hash + 1)..], StringComparison.Ordinal)
                ? null
                : $"`{token}`: {path} does not contain '{token[(hash + 1)..]}'";
        }

        var test = TestName().Match(token);
        if (!test.Success)
        {
            return $"`{token}`: neither a path nor Class.Method";
        }

        var declaresClass = new Regex($@"\bclass {test.Groups["class"].Value}\b");
        return TestSources.Value.Any(s => declaresClass.IsMatch(s) && s.Contains($" {test.Groups["method"].Value}(", StringComparison.Ordinal))
            ? null
            : $"`{token}`: no test method {test.Groups["method"].Value} in a class {test.Groups["class"].Value} under tests/";
    }

    private static List<string> Tokens(string cell) => [.. CodeSpan().Matches(cell).Select(m => m.Groups[1].Value)];

    private static string Read(string name) => File.ReadAllText(Path.Combine(RequirementsDirectory, name)).ReplaceLineEndings("\n");

    private static List<MatrixRow> Matrix() =>
    [
        .. Read("TRACEABILITY.md").Split('\n')
            .Where(l => RequirementId().IsMatch(l))
            .Select(l => l.Split('|').Select(c => c.Trim()).ToArray())
            .Select(c => new MatrixRow(c[1], StatusWord(c[2]), c[3], c[4], c.Length > 6 ? c[5] : string.Empty)),
    ];

    private static string StatusWord(string cell) =>
        cell.Replace("*", string.Empty, StringComparison.Ordinal).Split(' ', 2)[0].Trim().ToLowerInvariant();

    private sealed record MatrixRow(string Id, string Status, string Code, string Tests, string Notes);

    [GeneratedRegex(@"^\| (?<id>(?:UC|US|W|NFR)\d{2}|(?:TR|LOC|CMP|CON)-\d{1,2}|S7-[A-Z]\d) \|", RegexOptions.Multiline)]
    private static partial Regex RequirementId();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex CodeSpan();

    [GeneratedRegex(@"#\d+")]
    private static partial Regex IssueReference();

    [GeneratedRegex(@"^(?<class>[A-Z][A-Za-z0-9_]*)\.(?<method>[A-Za-z_][A-Za-z0-9_]*)$")]
    private static partial Regex TestName();
}
