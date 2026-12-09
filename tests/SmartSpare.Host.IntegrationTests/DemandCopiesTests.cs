extern alias runner;

using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
using SmartSpare.Host.IntegrationTests.Support;
using runner::SmartSpare.MigrationRunner;

namespace SmartSpare.Host.IntegrationTests;

/// <summary>
/// The <c>demand-copies</c> check (STAGE_10_PLAN R14) on the demo database: after the demo pipeline Forecasting's copy
/// matches what Inventory published, and a week published again but not yet applied is counted as missing.
/// </summary>
[Trait("Category", "Integration")]
[Collection(DemoDatabaseGroup.Name)]
public sealed class DemandCopiesTests(DemoDatabaseFixture database)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task After_the_demo_pipeline_the_copy_is_complete_and_a_newer_unapplied_revision_is_missing()
    {
        var state = await DemandCopies.ReadAsync(database.MigratorConnectionString, null, Ct);

        state.Published.ShouldBeGreaterThan(0L, "the demo pipeline published the demand weeks");
        state.CopyRows.ShouldBeGreaterThan(0L);
        (state.Missing, state.Dirty, state.Complete).ShouldBe((0L, 0L, true), state.ToString());
        state.LastApplied.ShouldNotBeNull();

        // Inventory publishes one week again; until Forecasting applies it, the copy is behind by exactly that week.
        const string week = "(SELECT warehouse_id, week_start FROM inventory.demand_week_publication WHERE revision > 0 ORDER BY warehouse_id, week_start LIMIT 1)";
        await database.ScalarAsync<int>($"WITH w AS {week} UPDATE inventory.demand_week_publication p SET revision = p.revision + 1 FROM w WHERE (p.warehouse_id, p.week_start) = (w.warehouse_id, w.week_start) RETURNING 1");
        try
        {
            var behind = await DemandCopies.ReadAsync(database.MigratorConnectionString, state.LastApplied!.Value.AddDays(-1), Ct);
            (behind.Missing, behind.Complete).ShouldBe((1L, false), behind.ToString());
            behind.AppliedSince.ShouldBeGreaterThan(0L, "the weeks applied after a moment before the last one are counted");
        }
        finally
        {
            await database.ScalarAsync<int>($"WITH w AS {week} UPDATE inventory.demand_week_publication p SET revision = p.revision - 1 FROM w WHERE (p.warehouse_id, p.week_start) = (w.warehouse_id, w.week_start) RETURNING 1");
        }
    }
}

/// <summary>The check's options and its waiting, without a database.</summary>
public sealed class DemandCopiesCheckTests
{
    private static readonly DemandCopyState Behind = new(728, 700, 0, 100_000, DateTimeOffset.UnixEpoch, 0);
    private static readonly DemandCopyState Done = Behind with { Applied = 728 };

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(new string[0], 0, null)]
    [InlineData(new[] { "demand-copies", "--wait", "900" }, 900, null)]
    [InlineData(new[] { "demand-copies", "--since", "2026-12-09T19:07:00Z", "--wait", "0" }, 0, "2026-12-09T19:07:00Z")]
    public void Options_are_read_from_the_arguments(string[] args, int seconds, string? since)
    {
        var (wait, at, error) = DemandCopies.ParseOptions(args);

        error.ShouldBeNull();
        wait.ShouldBe(TimeSpan.FromSeconds(seconds));
        at.ShouldBe(since is null ? null : DateTimeOffset.Parse(since, System.Globalization.CultureInfo.InvariantCulture));
    }

    [Theory]
    [InlineData("--wait")]
    [InlineData("--wait", "soon")]
    [InlineData("--since", "yesterday")]
    public void A_malformed_option_is_refused(params string[] args) =>
        DemandCopies.ParseOptions(args).Error.ShouldNotBeNull();

    [Fact]
    public void Missing_and_unpublished_weeks_make_the_copy_incomplete()
    {
        (Behind.Missing, Behind.Complete).ShouldBe((28L, false));
        Done.Complete.ShouldBeTrue();
        (Done with { Dirty = 3 }).Complete.ShouldBeFalse("a change Inventory has not published yet is not in the copy either");
    }

    [Fact]
    public async Task The_check_waits_until_the_copy_is_complete()
    {
        var clock = new FakeTimeProvider();
        var readings = new Queue<DemandCopyState>([Behind, Behind, Done]);

        var complete = await DemandCopies.CheckAsync(Read(clock, readings), TimeSpan.FromMinutes(15), TimeSpan.Zero, clock, NullLogger.Instance, Ct);

        complete.ShouldBeTrue();
        readings.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_check_gives_up_when_the_wait_is_over_and_reads_once_without_a_wait()
    {
        var clock = new FakeTimeProvider();
        var readings = new Queue<DemandCopyState>(Enumerable.Repeat(Behind, 10));

        (await DemandCopies.CheckAsync(Read(clock, readings), TimeSpan.FromSeconds(30), TimeSpan.Zero, clock, NullLogger.Instance, Ct)).ShouldBeFalse();
        readings.Count.ShouldBe(7, "three readings: each takes 10 s, and the third ends at the end of the wait");

        (await DemandCopies.CheckAsync(Read(clock, readings), TimeSpan.Zero, TimeSpan.Zero, clock, NullLogger.Instance, Ct)).ShouldBeFalse();
        readings.Count.ShouldBe(6, "no wait: one reading");
    }

    // Each reading takes ten seconds of the fake clock, so the wait runs out without real time passing.
    private static Func<CancellationToken, Task<DemandCopyState>> Read(FakeTimeProvider clock, Queue<DemandCopyState> readings) => _ =>
    {
        var state = readings.Dequeue();
        clock.Advance(TimeSpan.FromSeconds(10));
        return Task.FromResult(state);
    };
}
