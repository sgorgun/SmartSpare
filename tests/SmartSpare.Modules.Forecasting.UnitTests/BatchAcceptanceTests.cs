using SmartSpare.ApiContracts.Forecasting;
using SmartSpare.Infrastructure.Messaging;
using SmartSpare.Modules.Forecasting.Domain.Recommendations;
using SmartSpare.Modules.Forecasting.Features.Recommendations;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;
using SmartSpare.SharedKernel;
using Microsoft.Extensions.Logging.Abstractions;

namespace SmartSpare.Modules.Forecasting;

/// <summary>
/// Accepting purchases in a batch (#657): which recommendations a batch takes and why it leaves the others out, the limits of
/// a request, and that one refused or failed item never hides the result of another.
/// </summary>
public sealed class BatchAcceptanceTests
{
    private static readonly BatchCandidate Good = new(1, "9311", "open", "purchase", true, false, 7, 120.50m);

    [Fact]
    public void An_open_purchase_in_scope_with_a_supplier_and_a_price_joins_a_batch() => BatchAcceptance.Refusal(Good).ShouldBeNull();

    [Theory]
    [InlineData("accepted", "purchase", true, false, true, nameof(BatchRefusal.NotOpen))]
    [InlineData("expired", "transfer", false, true, false, nameof(BatchRefusal.NotOpen))]     // the first reason is the one shown
    [InlineData("open", "transfer", true, false, true, nameof(BatchRefusal.Transfer))]
    [InlineData("open", "purchase", false, false, true, nameof(BatchRefusal.OutOfBrandScope))]
    [InlineData("open", "purchase", true, true, false, nameof(BatchRefusal.NoSupplier))]
    [InlineData("open", "purchase", true, false, false, nameof(BatchRefusal.NoEurPrice))]
    public void Everything_else_is_left_out_with_its_reason(string status, string kind, bool inScope, bool noSupplier, bool priced, string reason)
    {
        var candidate = Good with { Status = status, Kind = kind, InScope = inScope, NoSupplier = noSupplier, EstimatedCostEur = priced ? 1m : null };

        BatchAcceptance.Refusal(candidate).ToString().ShouldBe(reason);
    }

    [Fact]
    public void Every_reason_is_one_the_contract_names() =>
        Enum.GetNames<BatchRefusal>().ShouldBe(
            [BatchRefusals.NotOpen, BatchRefusals.Transfer, BatchRefusals.OutOfBrandScope, BatchRefusals.NoSupplier, BatchRefusals.NoEurPrice]);

    [Fact]
    public void A_selection_counts_lines_suppliers_and_cost_of_what_it_accepts_only()
    {
        var selection = BatchAcceptance.Select(
        [
            Good, Good with { Id = 2, EstimatedCostEur = 10m }, Good with { Id = 3, SupplierId = 8, EstimatedCostEur = 0m },
            Good with { Id = 4, SupplierId = 9, EstimatedCostEur = null }, Good with { Id = 5, Kind = "transfer", EstimatedCostEur = 999m },
        ]);

        selection.Accepted.Select(c => c.Id).ShouldBe([1L, 2L, 3L]);
        (selection.Suppliers, selection.TotalEur).ShouldBe((2, 130.50m));
        selection.LeftOut.Select(l => (l.Candidate.Id, l.Reason)).ShouldBe([(4L, BatchRefusal.NoEurPrice), (5L, BatchRefusal.Transfer)]);
    }

    [Fact]
    public void An_empty_filter_result_selects_nothing()
    {
        var selection = BatchAcceptance.Select([]);

        (selection.Accepted.Count, selection.LeftOut.Count, selection.Suppliers, selection.TotalEur).ShouldBe((0, 0, 0, 0m));
    }

    [Theory]
    [InlineData("accept", null, true, false, "purchase", true, true, "Forecasting.OutOfBrandScope")]
    [InlineData("accept", null, true, true, "transfer", true, true, "Forecasting.NotAPurchase")]
    [InlineData("accept", null, false, true, "transfer", true, true, null)]             // on its own a transfer is accepted
    [InlineData("accept", null, true, true, "purchase", false, true, "Forecasting.NoEurPrice")]
    [InlineData("accept", null, false, true, "purchase", false, true, null)]            // the single decision needs no EUR price
    [InlineData("accept", null, true, true, "purchase", true, false, "Forecasting.NoSupplier")]
    [InlineData("accept", null, false, true, "purchase", true, false, "Forecasting.NoSupplier")]
    [InlineData("reject", null, false, true, "purchase", true, false, null)]            // without a supplier it can still be rejected
    [InlineData("override", 5.0, false, true, "purchase", true, true, "Forecasting.OverrideSameQuantity")]
    [InlineData("override", 6.0, false, true, "purchase", true, true, null)]
    public void One_set_of_rules_decides_alone_and_in_a_batch(
        string decision, double? quantity, bool inBatch, bool inScope, string kind, bool priced, bool supplied, string? code)
    {
        var target = new DecisionTarget(1, kind, "open", "9311", 2, 4821, kind == "transfer" ? (short)3 : null, supplied ? 7 : null, 5m, !supplied, 1, priced ? 10m : null);
        var command = new DecideRecommendationCommand(1, decision, quantity is { } q ? (decimal)q : null, "reason", 9311);

        RecommendationDecider.Refusal(command, target, inScope, inBatch)?.Code.ShouldBe(code);
        (RecommendationDecider.Refusal(command, target, inScope, inBatch) is null).ShouldBe(code is null);
    }

    [Fact]
    public async Task A_refused_item_does_not_stop_the_others_and_every_item_is_answered_in_order()
    {
        var handler = new Items { [2] = () => RecommendationDecider.NoSupplier };

        var result = (await Batch(handler).HandleAsync(Request(1, 2, 3), TestContext.Current.CancellationToken)).Value;

        (result.Accepted, result.Refused).ShouldBe((2, 1));
        result.Results.Select(r => (r.Id, r.Accepted, r.Code)).ShouldBe([(1L, true, null), (2L, false, "Forecasting.NoSupplier"), (3L, true, null)]);
        result.Results[1].Message.ShouldBe(RecommendationDecider.NoSupplier.Description);
        handler.Handled.ShouldBe([(1L, 101u), (2L, 102u), (3L, 103u)], "each with the version that was read");
    }

    [Fact]
    public async Task An_unexpected_error_stops_the_batch_but_keeps_the_results_so_far()
    {
        var handler = new Items { [2] = () => throw new InvalidOperationException("connection lost") };

        var result = (await Batch(handler).HandleAsync(Request(1, 2, 3), TestContext.Current.CancellationToken)).Value;

        result.Results.Select(r => (r.Id, r.Accepted, r.Code))
            .ShouldBe([(1L, true, null), (2L, false, "Forecasting.BatchInterrupted"), (3L, false, "Forecasting.BatchNotAttempted")]);
        handler.Handled.Select(h => h.Id).ShouldBe([1L, 2L], "nothing is attempted after the error");
        result.Results[1].Message!.ShouldNotContain("connection lost", Case.Insensitive, "internals stay in the log");
    }

    [Fact]
    public async Task A_cancelled_request_is_cancelled()
    {
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var handler = new Items { [1] = () => throw new OperationCanceledException(cancelled.Token) };

        await Should.ThrowAsync<OperationCanceledException>(() => Batch(handler).HandleAsync(Request(1), cancelled.Token));
    }

    [Fact]
    public async Task A_batch_has_one_to_a_hundred_different_items_with_versions()
    {
        await RefusedAsync(new AcceptBatchRequest([]), "at least one");
        await RefusedAsync(new AcceptBatchRequest(null!), "at least one");
        await RefusedAsync(Request([.. Enumerable.Range(1, 101).Select(i => (long)i)]), "at most 100");
        await RefusedAsync(Request(1, 1), "only once");
        await RefusedAsync(new AcceptBatchRequest([new(1, " ")]), "version");
        await RefusedAsync(new AcceptBatchRequest([null!]), "version");

        var full = new Items();
        (await Batch(full).HandleAsync(Request([.. Enumerable.Range(1, 100).Select(i => (long)i)]), TestContext.Current.CancellationToken)).Value.Accepted.ShouldBe(100);
    }

    private static async Task RefusedAsync(AcceptBatchRequest request, string message)
    {
        var handler = new Items();
        var result = await Batch(handler).HandleAsync(request, TestContext.Current.CancellationToken);

        result.Error.ShouldBeOfType<ValidationError>().Errors.Values.SelectMany(v => v).ShouldHaveSingleItem().ShouldContain(message);
        handler.Handled.ShouldBeEmpty("nothing is decided");
    }

    private static AcceptBatch Batch(Items handler) => new(handler, NullLogger<AcceptBatch>.Instance);

    private static AcceptBatchRequest Request(params long[] ids) =>
        new([.. ids.Select(i => new AcceptBatchItem(i, (100 + i).ToString(System.Globalization.CultureInfo.InvariantCulture)))]);

    /// <summary>The item command: accepts unless an outcome is set for the id.</summary>
    private sealed class Items : Dictionary<long, Func<Result>>, ICommandHandler<AcceptPurchaseInBatchCommand>
    {
        public List<(long Id, uint Version)> Handled { get; } = [];

        public Task<Result> Handle(AcceptPurchaseInBatchCommand command, CancellationToken cancellationToken)
        {
            Handled.Add((command.Id, command.Version ?? 0));
            return Task.FromResult(TryGetValue(command.Id, out var outcome) ? outcome() : Result.Success());
        }
    }
}
