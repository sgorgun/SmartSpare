using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>The limits of accepting purchases in batches (#657).</summary>
public static class BatchLimits
{
    /// <summary>The most purchases one request accepts.</summary>
    public const int MaxItems = 100;

    /// <summary>The most recommendations a preview covers; above it the filter must be narrowed.</summary>
    public const int MaxPreview = 2000;
}

/// <summary>Why a recommendation cannot be accepted in a batch (<see cref="RecommendationSummary.BatchRefusal"/>, the preview).</summary>
public static class BatchRefusals
{
    public const string NotOpen = "NotOpen";
    public const string Transfer = "Transfer";
    public const string OutOfBrandScope = "OutOfBrandScope";
    public const string NoSupplier = "NoSupplier";
    public const string NoEurPrice = "NoEurPrice";
}

/// <summary>One purchase to accept, with the version the planner read.</summary>
[Description("A purchase recommendation to accept, with the version that was read.")]
public sealed record AcceptBatchItem(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("The version read from the list or the preview; a changed recommendation is refused.")] string Version);

/// <summary>Body of accepting purchases in a batch.</summary>
[Description("The purchase recommendations to accept as proposed.")]
public sealed record AcceptBatchRequest(
    [property: Description("1 to 100 purchases, each at most once.")] IReadOnlyList<AcceptBatchItem> Items);

/// <summary>What happened to one item of a batch.</summary>
[Description("The result of one item: accepted, or the error code and message of its refusal.")]
public sealed record AcceptBatchItemResult(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("True when the decision is recorded; Procurement has not answered yet.")] bool Accepted,
    [property: Description("The error code of a refusal; null when accepted.")] string? Code,
    [property: Description("Why the item was refused, in plain language; null when accepted.")] string? Message);

/// <summary>The answer of a batch: every item's result, in the order of the request.</summary>
[Description("How many items were accepted and refused, and the result of each.")]
public sealed record AcceptBatchResult(
    [property: Description("Items whose decision is recorded and awaits fulfilment.")] int Accepted,
    [property: Description("Items that were refused; they are unchanged.")] int Refused,
    [property: Description("Every item's result, in the order of the request.")] IReadOnlyList<AcceptBatchItemResult> Results);

/// <summary>A purchase a batch can accept, with what a person needs to recognise it.</summary>
[Description("A purchase that can be accepted in a batch.")]
public sealed record BatchPurchase(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("The version to send back.")] string Version,
    [property: Description("OEM part number.")] string? OemPartNumber,
    [property: Description("Code of the hub that is short.")] string? Hub);

/// <summary>A matching recommendation that a batch leaves out.</summary>
[Description("A recommendation that matches the filter but cannot be accepted in a batch.")]
public sealed record LeftOutRecommendation(
    [property: Description("Recommendation id.")] long Id,
    [property: Description("OEM part number.")] string? OemPartNumber,
    [property: Description("Code of the hub that is short.")] string? Hub,
    [property: Description("Transfer, OutOfBrandScope, NoSupplier or NoEurPrice.")] string Reason);

/// <summary>What accepting everything a filter matches would do, read at one moment.</summary>
[Description("What a batch over a filter would accept: lines, suppliers and cost, the exact items and versions, and what is left out and why.")]
public sealed record AcceptBatchPreview(
    [property: Description("Purchases that can be accepted.")] int Lines,
    [property: Description("Different suppliers among them.")] int Suppliers,
    [property: Description("Their total estimated cost in EUR, at the prices of the forecast run.")] decimal TotalEur,
    [property: Description("The purchases with their versions, to send in requests of at most 100.")] IReadOnlyList<BatchPurchase> Items,
    [property: Description("Matching open recommendations a batch does not accept.")] IReadOnlyList<LeftOutRecommendation> LeftOut);

public sealed class AcceptBatchRequestValidator : AbstractValidator<AcceptBatchRequest>
{
    public AcceptBatchRequestValidator()
    {
        RuleFor(r => r.Items)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Choose at least one purchase.")
            .Must(items => items.Count <= BatchLimits.MaxItems).WithMessage($"A batch has at most {BatchLimits.MaxItems} purchases.")
            .Must(items => items.All(i => i is not null && !string.IsNullOrWhiteSpace(i.Version))).WithMessage("Every purchase needs its id and the version that was read.")
            .Must(items => items.DistinctBy(i => i.Id).Count() == items.Count).WithMessage("Every purchase can be in a batch only once.");
    }
}
