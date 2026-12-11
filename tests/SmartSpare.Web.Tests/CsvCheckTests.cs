using System.Text;
using Bunit;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;
using MudBlazor;
using SmartSpare.Web.Client.Features.MasterData;
using SmartSpare.Web.Client.Workers;

namespace SmartSpare.Web.Tests;

/// <summary>The CSV check the Web Worker runs before an import is sent (#586, ADR 0037).</summary>
public sealed class CsvCheckTests : ClientTestContext
{
    private readonly FakeCsvClient _catalog = new();

    public CsvCheckTests()
    {
        Services.AddScoped<CatalogClient>(_ => _catalog);
        Services.AddLogging();
        UseWebAssemblyRenderer();
        Render<MudPopoverProvider>();
    }

    [Fact]
    public void A_valid_file_has_its_rows_and_header_and_no_finding()
    {
        var result = CsvCheck.Check("code,name,direction,requires_note\r\nA,Scrap,OUT,false\r\nB,Found,IN,true\r\n", 50_000);

        (result.Rows, result.Delimiter, result.IssueCount, result.Blocking).ShouldBe((2, ",", 0, false));
        result.Header.ShouldBe(["code", "name", "direction", "requires_note"]);
    }

    [Fact]
    public void Quotes_hold_separators_doubled_quotes_and_line_breaks()
    {
        var result = CsvCheck.Check("code,name\nA,\"Seal, \"\"kit\"\"\nwith two lines\"\nB,Filter\n", 50_000);

        (result.Rows, result.IssueCount).ShouldBe((2, 0));
    }

    [Fact]
    public void A_record_with_another_field_count_is_named_by_its_line()
    {
        var result = CsvCheck.Check("code,name,direction\nA,Scrap,OUT\nB,Found\n\nC,X,IN,extra\n", 50_000);

        result.Issues.ShouldBe([new CsvCheckIssue(3, "FieldCount", 3, 2), new CsvCheckIssue(5, "FieldCount", 3, 4)]);
        result.Blocking.ShouldBeFalse("the server's dry run reports the rows; only an unreadable file is held back");
    }

    [Fact]
    public void Empty_and_repeated_codes_are_found_case_insensitively()
    {
        var result = CsvCheck.Check("code,name\nA,x\n,y\na,z\n", 50_000);

        result.Issues.ShouldBe([new CsvCheckIssue(3, "EmptyCode"), new CsvCheckIssue(4, "DuplicateCode", 0, 2)]);
    }

    [Fact]
    public void An_unclosed_quote_blocks_the_file()
    {
        var result = CsvCheck.Check("code,name\nA,\"never closed\nB,x\n", 50_000);

        result.Issues.ShouldBe([new CsvCheckIssue(2, "UnclosedQuote")]);
        result.Blocking.ShouldBeTrue();
    }

    [Fact]
    public void The_separator_is_chosen_as_the_server_chooses_it_and_a_byte_order_mark_is_ignored()
    {
        var result = CsvCheck.Check("﻿code;name;note\nA;x,y;z\n", 50_000);

        (result.Delimiter, result.Rows, result.IssueCount).ShouldBe((";", 1, 0));
        result.Header[0].ShouldBe("code");
    }

    [Fact]
    public void More_rows_than_the_server_takes_block_the_file()
    {
        var text = new StringBuilder("code,name\n");
        for (var i = 0; i < 11; i++)
        {
            text.Append('C').Append(i).Append(",x\n");
        }

        CsvCheck.Check(text.ToString(), 10).Blocking.ShouldBeTrue();
    }

    [Fact]
    public void Findings_beyond_the_list_are_counted()
    {
        var text = new StringBuilder("code,name\n");
        for (var i = 0; i < 250; i++)
        {
            text.Append("A,x\n");
        }

        var result = CsvCheck.Check(text.ToString(), 50_000);

        (result.Issues.Count, result.IssueCount).ShouldBe((CsvCheck.MaxIssues, 249));
    }

    [Fact]
    public void The_panel_checks_a_file_first_and_does_not_send_one_the_server_could_not_read()
    {
        var panel = Render<CsvPanel>(p => p.Add(c => c.Route, "api/v1/inventory/adjustment-reasons").Add(c => c.MayImport, true));

        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("code,name\nA,\"open\n", "broken.csv"));

        panel.WaitForAssertion(() => panel.Find("[data-testid=csv-local-blocked]").TextContent.ShouldContain("was not sent"));
        panel.Find("[data-testid=csv-local-issues]").TextContent.ShouldContain("never closed");
        _catalog.Calls.ShouldBeEmpty("a file the server cannot read is not uploaded");
    }

    [Fact]
    public void The_panel_shows_the_local_check_and_then_the_servers_preview()
    {
        var panel = Render<CsvPanel>(p => p.Add(c => c.Route, "api/v1/inventory/adjustment-reasons").Add(c => c.MayImport, true));

        panel.FindComponent<InputFile>().UploadFiles(InputFileContent.CreateFromText("code,name\nA,x\nA,y\n", "reasons.csv"));

        panel.WaitForAssertion(() => panel.Find("[data-testid=csv-counts]").TextContent.ShouldContain("21 rows"));
        panel.Find("[data-testid=csv-local-check]").TextContent.ShouldContain("Checked 2 rows of 2 columns");
        panel.Find("[data-testid=csv-local-issues]").TextContent.ShouldContain("already on line 2");
        _catalog.Calls.ShouldHaveSingleItem().DryRun.ShouldBeTrue();
    }
}
