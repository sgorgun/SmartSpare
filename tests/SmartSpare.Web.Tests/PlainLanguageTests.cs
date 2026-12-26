using System.Text.RegularExpressions;
using FluentValidation;
using SmartSpare.ApiContracts;
using SmartSpare.ApiContracts.Inventory;
using SmartSpare.ApiContracts.Procurement;

namespace SmartSpare.Web.Tests;

/// <summary>The validators' messages and the selects speak the form's language (#662): labels, not member names, and never a "0".</summary>
public sealed partial class PlainLanguageTests
{
    /// <summary>Selects of a number that is always chosen: a preselected first entry, or a fixed list of days.</summary>
    private static readonly string[] AlwaysChosen = ["DueMaintenancePage.razor", "EmployeesPage.razor", "MachineEditor.razor"];

    [Theory]
    [InlineData("SafetyStock", "Safety stock")]
    [InlineData("PageSize", "Page size")]
    [InlineData("Moq", "Minimum order quantity")]
    [InlineData("Name", "Name")]
    public void A_field_is_called_what_its_label_says(string member, string label) => PlainLanguage.Label(member).ShouldBe(label);

    [Fact]
    public void The_default_messages_are_plain_sentences()
    {
        Messages(new ChangeStockLevelsRequestValidator(), new ChangeStockLevelsRequest(-1, null)).ShouldBe(["Safety stock must be 0 or more."]);
        Messages(new ChangeStockLevelsRequestValidator(), new ChangeStockLevelsRequest(5, 4)).ShouldBe(["Maximum stock must not be below the safety stock."]);
        Messages(new CancelTransferRequestValidator(), new CancelTransferRequest(string.Empty)).ShouldBe(["Reason is required."]);
        Messages(new StockAdjustmentRequestValidator(), new StockAdjustmentRequest(1, 1, 1.2345m, 1, null))
            .ShouldBe(["Correction must have at most 12 digits, 3 of them after the decimal point."]);
        Messages(new PurchaseOrderReasonRequestValidator(), new PurchaseOrderReasonRequest(new string('x', 301))).ShouldAllBe(m => !m.Contains('\''));
    }

    [Fact]
    public void No_validator_message_quotes_a_member_name()
    {
        // Every rule's own sentence, from every validator of the contracts, before a value is filled in.
        var quoted = typeof(PlainLanguage).Assembly.GetTypes()
            .Where(t => typeof(IValidator).IsAssignableFrom(t) && !t.IsAbstract && !t.ContainsGenericParameters && t.GetConstructor(Type.EmptyTypes) is not null)
            .SelectMany(t => ((IValidator)Activator.CreateInstance(t)!).CreateDescriptor().Rules.SelectMany(r => r.Components.Select(c => $"{t.Name}: {c.GetUnformattedErrorMessage()}")))
            .Where(m => MemberInQuotes().IsMatch(m)).ToList();
        quoted.ShouldBeEmpty();
    }

    [Fact]
    public void A_select_of_a_record_starts_empty_not_at_zero()
    {
        var web = Path.Combine(RepositoryRoot(), "src", "Web");
        var offenders = Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories)
            .Where(f => !AlwaysChosen.Contains(Path.GetFileName(f)) && NumberSelect().IsMatch(File.ReadAllText(f)))
            .Select(Path.GetFileName).ToList();
        offenders.ShouldBeEmpty("a MudSelect of a non-nullable number shows \"0\" until something is chosen: use T=\"short?\"");
    }

    private static List<string> Messages<T>(IValidator<T> validator, T value) => [.. validator.Validate(value).Errors.Select(e => e.ErrorMessage)];

    private static string RepositoryRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "SmartSpare.slnx")))
        {
            folder = folder.Parent;
        }

        return folder.ShouldNotBeNull().FullName;
    }

    [GeneratedRegex("'(\\{PropertyName\\}|[A-Z][a-z]+( [A-Z][a-z]+)*)'")]
    private static partial Regex MemberInQuotes();

    [GeneratedRegex("<MudSelect T=\"(short|int|long)\"")]
    private static partial Regex NumberSelect();
}
