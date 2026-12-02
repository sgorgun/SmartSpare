namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>One part's history inside a demand key (ADR 0027 decision 5): already scaled by its supersession factor.</summary>
internal sealed record MemberSeries(long PartId, IReadOnlyList<double> History);

/// <summary>
/// Pooling by the demand key (STAGE_8_PLAN 4.1): a key's series is the sum of its members' histories (each already moved
/// to the end of its supersession chain and scaled by its factor), so no demand is counted twice. The group forecast is
/// split back to the members by their share of the last 52 periods; when every share is zero the stocked member takes it
/// all. A group is pooled only where the pooled backtest beat the members'.
/// </summary>
internal static class Pooling
{
    public const int ShareWindow = 52;

    /// <summary>The pooled series: the period-by-period sum of the members (all of the same length).</summary>
    public static double[] Pool(IReadOnlyList<MemberSeries> members)
    {
        ArgumentNullException.ThrowIfNull(members);
        if (members.Count == 0)
        {
            return [];
        }

        var length = members[0].History.Count;
        if (members.Any(m => m.History.Count != length))
        {
            throw new ArgumentException("Members of a demand key cover the same periods.", nameof(members));
        }

        var pooled = new double[length];
        foreach (var member in members)
        {
            for (var t = 0; t < length; t++)
            {
                pooled[t] += member.History[t];
            }
        }

        return pooled;
    }

    /// <summary>Each member's share of the last <see cref="ShareWindow"/> periods; the stocked member gets 1 when all are 0.</summary>
    public static IReadOnlyDictionary<long, double> Shares(IReadOnlyList<MemberSeries> members, long stockedPartId)
    {
        ArgumentNullException.ThrowIfNull(members);
        var recent = members.ToDictionary(m => m.PartId, m => m.History.Skip(Math.Max(0, m.History.Count - ShareWindow)).Sum());
        var total = recent.Values.Sum();
        return total > 0
            ? recent.ToDictionary(r => r.Key, r => r.Value / total)
            : members.ToDictionary(m => m.PartId, m => m.PartId == stockedPartId ? 1.0 : 0.0);
    }

    /// <summary>The group forecast split by <paramref name="shares"/>; each member's periods sum back to the group's.</summary>
    public static IReadOnlyDictionary<long, double[]> Split(IReadOnlyList<double> groupForecast, IReadOnlyDictionary<long, double> shares)
    {
        ArgumentNullException.ThrowIfNull(groupForecast);
        ArgumentNullException.ThrowIfNull(shares);
        return shares.ToDictionary(s => s.Key, s => groupForecast.Select(f => f * s.Value).ToArray());
    }

    /// <summary>Whether to pool a group: only if its pooled validation RMSSE is lower than the members' mean.</summary>
    public static bool ShouldPool(double? pooledRmsse, IReadOnlyCollection<double?> memberRmsse)
    {
        ArgumentNullException.ThrowIfNull(memberRmsse);
        var scored = memberRmsse.Where(r => r is not null).Select(r => r!.Value).ToList();
        return pooledRmsse is { } pooled && scored.Count > 0 && pooled < scored.Average();
    }
}
