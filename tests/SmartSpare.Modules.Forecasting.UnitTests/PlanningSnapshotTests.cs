using SmartSpare.Infrastructure.Messaging.Outbox;
using SmartSpare.Modules.Forecasting.Contracts;
using SmartSpare.Modules.Forecasting.Domain.Planning;

namespace SmartSpare.Modules.Forecasting;

/// <summary>When a planning snapshot is complete or timed out (STAGE_8_PLAN 2.2, PR 8g1a2), and its request on the wire.</summary>
public sealed class PlanningSnapshotTests
{
    private static readonly DateTimeOffset Requested = new(2026, 12, 3, 9, 0, 0, TimeSpan.Zero);
    private static readonly SnapshotSource[] Stock = [SnapshotSource.Stock];

    [Fact]
    public void A_snapshot_is_complete_when_every_expected_hub_answered_every_required_source()
    {
        var progress = SnapshotCompleteness.Evaluate([3, 5], Stock, [(3, SnapshotSource.Stock), (5, SnapshotSource.Stock)], Requested, Requested.AddSeconds(5));

        progress.Status.ShouldBe(SnapshotStatus.Complete);
        progress.Missing.ShouldBeEmpty();
        SnapshotCompleteness.Evaluate([], Stock, [], Requested, Requested).Status.ShouldBe(SnapshotStatus.Complete, "no active hub, nothing to wait for");
    }

    [Fact]
    public void A_missing_answer_waits_until_the_timeout_and_then_fails_with_the_hubs_named()
    {
        var answered = new List<(short, SnapshotSource)> { (3, SnapshotSource.Stock), (9, SnapshotSource.Stock) };

        var waiting = SnapshotCompleteness.Evaluate([3, 5, 7], Stock, answered, Requested, Requested + SnapshotCompleteness.Timeout - TimeSpan.FromSeconds(1));
        var late = SnapshotCompleteness.Evaluate([3, 5, 7], Stock, answered, Requested, Requested + SnapshotCompleteness.Timeout);

        waiting.Status.ShouldBe(SnapshotStatus.Awaiting);
        late.Status.ShouldBe(SnapshotStatus.TimedOut);
        late.Missing.ShouldBe([new MissingAnswer(5, SnapshotSource.Stock), new MissingAnswer(7, SnapshotSource.Stock)],
            "hub 9 answered without being expected and changes nothing");
        SnapshotCompleteness.Describe(late.Missing, new Dictionary<short, string> { [5] = "PNV" }).ShouldBe("PNV (stock), hub 7 (stock)");
        SnapshotCompleteness.Timeout.ShouldBe(TimeSpan.FromMinutes(10));
    }

    [Fact]
    public void Every_required_source_must_answer_for_every_hub()
    {
        var both = new[] { SnapshotSource.Stock, SnapshotSource.Maintenance };

        var progress = SnapshotCompleteness.Evaluate([3], both, [(3, SnapshotSource.Stock)], Requested, Requested);

        progress.Missing.ShouldBe([new MissingAnswer(3, SnapshotSource.Maintenance)]);
    }

    [Fact]
    public void PlanningSnapshotRequested_round_trips_through_the_outbox()
    {
        var sent = new PlanningSnapshotRequested(41, Requested, 12, IsBacktest: true) { OccurredAt = Requested };
        var message = IntegrationEventSerializer.ToOutboxMessage(sent);

        IntegrationEventSerializer.TypeName(typeof(PlanningSnapshotRequested))
            .ShouldBe("SmartSpare.Modules.Forecasting.Contracts.PlanningSnapshotRequested, SmartSpare.Modules.Forecasting.Contracts");
        IntegrationEventSerializer.Deserialize(message.Type, message.Payload).ShouldBe(sent);
    }
}
