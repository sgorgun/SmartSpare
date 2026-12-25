namespace SmartSpare.Modules.Forecasting.Domain.Recommendations;

/// <summary>Why a recommendation cannot be accepted in a batch (#657).</summary>
internal enum BatchRefusal
{
    NotOpen,
    Transfer,
    OutOfBrandScope,
    NoSupplier,
    NoEurPrice,
}

/// <summary>A recommendation as a batch sees it; <paramref name="InScope"/> says whether the user may decide for the part's brand.</summary>
internal sealed record BatchCandidate(
    long Id, string Version, string Status, string Kind, bool InScope, bool NoSupplier, int? SupplierId, decimal? EstimatedCostEur);

/// <summary>What a batch over some candidates accepts and leaves out.</summary>
internal sealed record BatchSelection(
    IReadOnlyList<BatchCandidate> Accepted, IReadOnlyList<(BatchCandidate Candidate, BatchRefusal Reason)> LeftOut, int Suppliers, decimal TotalEur);

/// <summary>
/// Which recommendations a batch accepts (#657): open purchases of the user's brands with a supplier and a known price in
/// EUR. The list, the preview and the batch itself use this one rule; <c>forecast.record_recommendation_decision</c> is its
/// database twin.
/// </summary>
internal static class BatchAcceptance
{
    /// <summary>The first reason against accepting it in a batch, or <see langword="null"/>.</summary>
    public static BatchRefusal? Refusal(BatchCandidate candidate)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        return candidate switch
        {
            { Status: not "open" } => BatchRefusal.NotOpen,
            { Kind: not "purchase" } => BatchRefusal.Transfer,
            { InScope: false } => BatchRefusal.OutOfBrandScope,
            { NoSupplier: true } => BatchRefusal.NoSupplier,
            { EstimatedCostEur: null } => BatchRefusal.NoEurPrice,
            _ => null,
        };
    }

    /// <summary>Splits the candidates, and counts the suppliers and the cost of what is accepted.</summary>
    public static BatchSelection Select(IEnumerable<BatchCandidate> candidates)
    {
        ArgumentNullException.ThrowIfNull(candidates);
        var accepted = new List<BatchCandidate>();
        var leftOut = new List<(BatchCandidate Candidate, BatchRefusal Reason)>();
        foreach (var candidate in candidates)
        {
            if (Refusal(candidate) is { } reason)
            {
                leftOut.Add((candidate, reason));
            }
            else
            {
                accepted.Add(candidate);
            }
        }

        return new BatchSelection(accepted, leftOut, accepted.Select(c => c.SupplierId).Distinct().Count(), accepted.Sum(c => c.EstimatedCostEur ?? 0));
    }
}
