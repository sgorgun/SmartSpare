namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>The Syntetos–Boylan demand classes (ADR 0008; <c>ref.demand_class</c>).</summary>
internal enum DemandClass
{
    Smooth,
    Erratic,
    Intermittent,
    Lumpy,
}

/// <summary>ADI, CV² and the class of one series; <see cref="Class"/> is null for a series without demand.</summary>
internal sealed record DemandProfile(int Periods, int NonZeroPeriods, double Adi, double Cv2, DemandClass? Class);

/// <summary>
/// Classifies a demand series by ADI and CV² (Syntetos, Boylan &amp; Croston 2005), as <c>mart.mv_demand_profile</c> and
/// <c>forecast.fn_classify_demand</c> do: the periods count from the first non-zero period to the last one of the series,
/// ADI = periods / non-zero periods, CV² = (population standard deviation of the non-zero sizes / their mean)², both
/// rounded to 3 decimals before the cut-offs ADI 1.32 and CV² 0.49 (lower bounds inclusive, as <c>ref.demand_class</c>).
/// </summary>
internal static class DemandClassifier
{
    public const double AdiCut = 1.32;

    public const double Cv2Cut = 0.49;

    public static DemandProfile Classify(IReadOnlyList<double> series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var first = -1;
        for (var t = 0; t < series.Count; t++)
        {
            if (series[t] > 0)
            {
                first = t;
                break;
            }
        }

        if (first < 0)
        {
            return new DemandProfile(0, 0, 0, 0, null);
        }

        var sizes = series.Skip(first).Where(x => x > 0).ToList();
        var periods = series.Count - first;
        var adi = Math.Round((double)periods / sizes.Count, 3, MidpointRounding.AwayFromZero);
        var mean = sizes.Average();
        var variance = sizes.Sum(x => (x - mean) * (x - mean)) / sizes.Count;
        var cv2 = Math.Round(mean == 0 ? 0 : variance / (mean * mean), 3, MidpointRounding.AwayFromZero);
        return new DemandProfile(periods, sizes.Count, adi, cv2, Of(adi, cv2));
    }

    /// <summary>
    /// The class of the series as of each origin, from the periods before it only (ADR 0034 amendment 7 R1, R2): what was known
    /// there, so nothing after an origin reaches a choice or a feature at it. Null where the series had no demand yet.
    /// </summary>
    public static List<DemandClass?> ClassesAt(IReadOnlyList<double> series, IReadOnlyList<int> origins)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(origins);
        return origins.Select(origin => Classify(series.Take(origin).ToList()).Class).ToList();
    }

    /// <summary>The class of an ADI and CV² pair, by the ranges of <c>ref.demand_class</c>.</summary>
    public static DemandClass Of(double adi, double cv2) => (adi < AdiCut, cv2 < Cv2Cut) switch
    {
        (true, true) => DemandClass.Smooth,
        (true, false) => DemandClass.Erratic,
        (false, true) => DemandClass.Intermittent,
        _ => DemandClass.Lumpy,
    };

    /// <summary>The code of <c>ref.demand_class</c>.</summary>
    public static string Code(DemandClass demandClass) => demandClass.ToString().ToUpperInvariant();

    /// <summary>The class of a stored code (<see cref="Code"/> reversed).</summary>
    public static DemandClass Parse(string code) => Enum.Parse<DemandClass>(code, ignoreCase: true);
}
