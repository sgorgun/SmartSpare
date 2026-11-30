using System.Text.RegularExpressions;

namespace SmartSpare.Web.Tests;

/// <summary>
/// Guards the bUnit tests against a known source of flaky failures (STAGE_7_PLAN 12.1, after #255 and after #260): a
/// click's render may finish after <c>Click()</c> returns, so looking an element up on the very next line with
/// <c>Find</c> sometimes misses one the click creates. The next line waits instead (<c>WaitForElement</c> or
/// <c>WaitForAssertion</c>).
/// </summary>
public sealed partial class TestStyleTests
{
    [Fact]
    public void No_test_finds_an_element_right_after_a_click_without_waiting()
    {
        var offenders = Directory.EnumerateFiles(TestsDirectory(), "*.cs")
            .Where(f => !f.EndsWith(nameof(TestStyleTests) + ".cs", StringComparison.Ordinal))
            .SelectMany(f => ClickThenFind().Matches(File.ReadAllText(f).ReplaceLineEndings("\n"))
                .Select(m => $"{Path.GetFileName(f)}: {m.Value.Trim().Replace("\n", " ", StringComparison.Ordinal)}"))
            .ToList();

        offenders.ShouldBeEmpty("after Click(), wait for the element (WaitForElement or WaitForAssertion) instead of Find");
    }

    [Fact]
    public void The_guard_recognises_a_find_after_a_click_and_accepts_a_wait()
    {
        ClickThenFind().IsMatch("page.Find(\"[data-testid=new]\").Click();\n        page.Find(\"[data-testid=save]\").Click();").ShouldBeTrue();
        ClickThenFind().IsMatch("page.Find(\"[data-testid=new]\").Click();\n        page.WaitForElement(\"[data-testid=save]\").Click();").ShouldBeFalse();
        ClickThenFind().IsMatch("page.FindAll(\"[data-testid=edit]\")[0].Click();\n\n        var template = page.Find(\"[data-testid=t]\").TextContent;")
            .ShouldBeTrue("an assignment after a blank line is the same race (found during 7n2b)");
    }

    private static string TestsDirectory()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "SmartSpare.slnx")))
        {
            directory = directory.Parent;
        }

        return Path.Combine(directory?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "tests", "SmartSpare.Web.Tests");
    }

    [GeneratedRegex(@"\.Click\(\);\n\s*(?:var \w+ = )?\w+\.Find\(")]
    private static partial Regex ClickThenFind();
}
