using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Infrastructure;

/// <summary>
/// The psql subset the demo refresh runs the demo dataset with (STAGE_7_PLAN 14.18). These pin the rules psql applies;
/// the integration test loads T001 through it and through real psql and requires the same database.
/// </summary>
public sealed class PsqlScriptTests
{
    private static readonly Dictionary<string, string> Vars = new(StringComparer.Ordinal)
    {
        ["go_live"] = "2026-11-16",
        ["parts"] = "2000",
        ["po_big"] = "17",
        ["gr_big_post_goods_receipt"] = "5",
    };

    [Fact]
    public void Statements_split_at_semicolons_outside_quotes_dollar_quotes_and_comments()
    {
        var steps = PsqlScript.Parse("""
            SELECT 'a;b'; -- c;d
            DO $$ BEGIN PERFORM 1; END $$;
            /* x; y */ SELECT "we;ird" FROM t;
            CREATE FUNCTION f() RETURNS int LANGUAGE sql AS $body$ SELECT 1; $body$;
            """);

        steps.OfType<PsqlScript.Sql>().Select(s => s.Text).ShouldBe(
        [
            "SELECT 'a;b';",
            "DO $$ BEGIN PERFORM 1; END $$;",
            "SELECT \"we;ird\" FROM t;",
            "CREATE FUNCTION f() RETURNS int LANGUAGE sql AS $body$ SELECT 1; $body$;",
        ]);
    }

    [Fact]
    public void A_gset_ends_its_statement_and_keeps_its_prefix()
    {
        var steps = PsqlScript.Parse("""
            SELECT 1 AS a \gset
            SELECT x FROM t WHERE id = :po_big \gset gr_big_
            SELECT 2;
            """);

        steps.ShouldBe(
        [
            new PsqlScript.Sql("SELECT 1 AS a", Gset: true),
            new PsqlScript.Sql("SELECT x FROM t WHERE id = :po_big", Gset: true, GsetPrefix: "gr_big_"),
            new PsqlScript.Sql("SELECT 2;"),
        ]);
    }

    [Fact]
    public void The_meta_commands_of_the_dataset_are_understood_and_any_other_is_refused()
    {
        PsqlScript.Parse("""
            \set ON_ERROR_STOP on
            \if :{?parts}
            \else
                \set parts 2000
            \endif
            """).ShouldBe(
        [
            new PsqlScript.Set("ON_ERROR_STOP", "on"),
            new PsqlScript.If("parts"),
            new PsqlScript.Else(),
            new PsqlScript.Set("parts", "2000"),
            new PsqlScript.EndIf(),
        ]);

        Should.Throw<FormatException>(() => PsqlScript.Parse("\\copy t FROM 'x.csv'\n")).Message.ShouldContain("Unsupported psql meta-command");
    }

    [Fact]
    public void Variables_are_replaced_as_psql_does_and_casts_assignments_and_quotes_are_left_alone()
    {
        PsqlScript.Interpolate("SELECT :'go_live'::date - 7, :parts, :po_big", Vars).ShouldBe("SELECT '2026-11-16'::date - 7, 2000, 17");
        PsqlScript.Interpolate("WHERE gr.id = :gr_big_post_goods_receipt GROUP BY 1", Vars).ShouldBe("WHERE gr.id = 5 GROUP BY 1");
        PsqlScript.Interpolate("SELECT x::text, ':parts', \":parts\"", Vars).ShouldBe("SELECT x::text, ':parts', \":parts\"");
        PsqlScript.Interpolate("DO $$ BEGIN v := :parts; END $$", Vars).ShouldBe("DO $$ BEGIN v := :parts; END $$", "nothing is replaced in a dollar-quoted body");
        PsqlScript.Interpolate("SELECT :unknown, :'unknown'", Vars).ShouldBe("SELECT :unknown, :'unknown'", "psql leaves a variable it has no value for");
        PsqlScript.Interpolate("SELECT :'v'", new Dictionary<string, string> { ["v"] = "O'Brien" }).ShouldBe("SELECT 'O''Brien'");
    }

    [Fact]
    public void Values_put_into_variables_read_as_psql_shows_them()
    {
        PsqlScript.ValueText(new DateTime(2026, 11, 16, 0, 0, 0, DateTimeKind.Unspecified)).ShouldBe("2026-11-16");
        PsqlScript.ValueText(new DateOnly(2027, 1, 3)).ShouldBe("2027-01-03");
        PsqlScript.ValueText(true).ShouldBe("t");
        PsqlScript.ValueText(42L).ShouldBe("42");
        PsqlScript.ValueText(9.000m).ShouldBe("9.000");
        PsqlScript.ValueText(DBNull.Value).ShouldBe(string.Empty);
        Should.Throw<NotSupportedException>(() => PsqlScript.ValueText(new long[] { 1, 2 }));
    }

    [Fact]
    public void The_demo_dataset_parses_with_every_gset_it_needs()
    {
        var steps = PsqlScript.Parse(File.ReadAllText(Path.Combine(RepositoryRoot(), "db", "testdata", "T001__demo_dataset.sql")));

        var gsets = steps.OfType<PsqlScript.Sql>().Where(s => s.Gset).ToList();
        gsets.Count.ShouldBeGreaterThan(10);
        gsets.ShouldContain(s => s.Text.EndsWith("AS go_live", StringComparison.Ordinal));
        gsets.ShouldContain(s => s.GsetPrefix == "gr_big_");
        steps.OfType<PsqlScript.Sql>().First().Text.ShouldBe("SET ROLE smartspare_owner;");
        steps.OfType<PsqlScript.Sql>().Last().Text.ShouldStartWith("SELECT 'parts' AS item");
    }

    private static string RepositoryRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "SmartSpare.slnx")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("SmartSpare.slnx not found.");
    }
}
