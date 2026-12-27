using System.Text.RegularExpressions;
using SmartSpare.Web.Client.Shared;

namespace SmartSpare.Web.Tests;

/// <summary>#662: one page header and one way to write a date, checked over every page's source, so a new page follows.</summary>
public sealed partial class PageHeaderAndDateTests
{
    [Fact]
    public void A_date_names_its_month_and_a_moment_has_24_hours()
    {
        new DateOnly(2027, 2, 4).ToDay().ShouldBe("4\u00A0Feb\u00A02027", "a narrow column must not split it");
        new DateOnly(2026, 12, 28).ToShortDay().ShouldBe("28 Dec");

        var local = new DateTime(2027, 2, 4, 14, 5, 0, DateTimeKind.Local);
        new DateTimeOffset(local).ToDay().ShouldBe("4\u00A0Feb\u00A02027");
        new DateTimeOffset(local).ToMoment().ShouldBe("4\u00A0Feb\u00A02027, 14:05");
        new DateTimeOffset(local).ToUniversalTime().ToMoment().ShouldBe("4\u00A0Feb\u00A02027, 14:05", "shown in local time");
    }

    [Fact]
    public void The_dates_among_a_records_changed_values_are_readable_and_other_values_stay()
    {
        var local = new DateTimeOffset(new DateTime(2027, 2, 4, 14, 5, 0, DateTimeKind.Local));
        Dates.Readable(local.ToUniversalTime().ToString("o")).ShouldBe("4\u00A0Feb\u00A02027, 14:05");
        Dates.Readable("2027-02-04").ShouldBe("4\u00A0Feb\u00A02027");
        foreach (var value in new[] { "2027-02-04 delivery", "2027-13-40", "2027-02-04T14:05:00", "400368", "12.5", "" })
        {
            Dates.Readable(value).ShouldBe(value);
        }
    }

    [Fact]
    public void Every_date_goes_through_the_shared_helper()
    {
        var own = Sources().Where(s => OwnDateFormat().IsMatch(s.Text)).Select(s => s.Name).ToList();
        own.ShouldBeEmpty("use ToDay, ToShortDay or ToMoment of Dates");

        var pickers = Sources().SelectMany(s => DatePicker().Matches(s.Text).Select(m => (s.Name, m.Value))).ToList();
        pickers.ShouldNotBeEmpty();
        pickers.Where(p => !p.Value.Contains("DateFormat=\"@Dates.DayFormat\"", StringComparison.Ordinal)).ShouldBeEmpty();
        Sources().Where(s => s.Text.Contains("InputType.Date\"", StringComparison.Ordinal)).Select(s => s.Name)
            .ShouldBeEmpty("the browser writes such a field in an order of its own; use MudDatePicker");
    }

    /// <summary>The area's title is in its tabs, above them; a page under tabs has no H1 of its own.</summary>
    [Fact]
    public void The_area_title_stands_above_the_tabs_and_is_the_only_first_level_heading()
    {
        var tabs = Sources().Where(s => s.Name.EndsWith("Tabs.razor", StringComparison.Ordinal)).ToList();
        tabs.Count.ShouldBe(5);
        foreach (var (name, text) in tabs)
        {
            var title = text.IndexOf("HtmlTag=\"h1\"", StringComparison.Ordinal);
            title.ShouldBeGreaterThan(-1, name);
            title.ShouldBeLessThan(text.IndexOf("<nav ", StringComparison.Ordinal), name);
        }

        var pages = Sources().Where(s => AreaTabs().IsMatch(s.Text)).ToList();
        pages.Count.ShouldBeGreaterThan(25);
        pages.Where(s => s.Text.Contains("HtmlTag=\"h1\"", StringComparison.Ordinal)).Select(s => s.Name).ShouldBeEmpty();
        Sources().Single(s => s.Name == "CatalogPage.razor").Text.ShouldNotContain("HtmlTag=\"h1\"");
    }

    private static List<(string Name, string Text)> Sources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "SmartSpare.slnx")))
        {
            root = root.Parent;
        }

        var separator = Path.DirectorySeparatorChar;
        return [.. Directory.EnumerateFiles(Path.Combine(root.ShouldNotBeNull().FullName, "src", "Web"), "*.razor", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !f.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .Select(f => (Path.GetFileName(f), File.ReadAllText(f)))];
    }

    // The standard date formats and custom ones; "o" and the value of a datetime-local field are for machines.
    [GeneratedRegex("""ToString\("([dDgGfFtTmMyY]"|(?!yyyy-MM-ddTHH:mm")[^"]*(yy|MM|dd|HH))|ToShortDateString|ToLongDateString""")]
    private static partial Regex OwnDateFormat();

    [GeneratedRegex("<MudDatePicker [^>]*>", RegexOptions.Singleline)]
    private static partial Regex DatePicker();

    [GeneratedRegex(@"^<(Fleet|Inventory|Procurement|Forecasting|Organisation)Tabs />", RegexOptions.Multiline)]
    private static partial Regex AreaTabs();
}
