namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>Which safety stock a plan used (STAGE_8_PLAN 14.2): the planner's level when a planner set it, else the computed one.</summary>
internal enum SafetyStockSource
{
    Computed,
    Planner,
}

/// <summary>The inputs of one hub × part plan; quantities are weekly, lead time and review period in weeks.</summary>
internal sealed record PlanInputs(
    IReadOnlyList<double> BaseForecast,
    IReadOnlyList<double> MaintenanceForecast,
    double Sigma,
    double LeadTimeWeeks,
    double ReviewWeeks,
    double ServiceLevel,
    double? PlannerSafetyStock);

/// <summary>
/// The NFR08 decomposition over the cover period R + L (STAGE_8_PLAN 5.2): (a) base demand over R, (b) maintenance over
/// R + L, (c) base demand over L (the lead-time buffer), (d) safety stock; with the reorder point and the mean weekly
/// demand d̄ over L.
/// </summary>
internal sealed record PlanFigures(
    double BaseOverReview,
    double MaintenanceOverCover,
    double LeadTimeBuffer,
    double SafetyStock,
    SafetyStockSource SafetyStockSource,
    double MeanWeeklyDemand,
    double ReorderPoint,
    double Z)
{
    /// <summary>a + b + c + d: what the stock position is checked against.</summary>
    public double Requirement => BaseOverReview + MaintenanceOverCover + LeadTimeBuffer + SafetyStock;
}

/// <summary>
/// Safety stock and reorder point (STAGE_8_PLAN 5.1–5.2, ADR 0034 decision 8 as amended):
/// <list type="bullet">
/// <item>SS = z · σ · √(L + R): the weekly run adds one review period, and √ assumes independent weekly errors;</item>
/// <item>ROP = d̄ · L + SS, with d̄ the mean weekly total (base + maintenance) forecast over L;</item>
/// <item>a planner's level ("set by planner") replaces the computed SS;</item>
/// <item>with R = 0 these are the formulas of STAGE_7_PLAN section 8.</item>
/// </list>
/// A fractional lead time takes the same fraction of the next week.
/// </summary>
internal static class StockPolicy
{
    public static PlanFigures Plan(PlanInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentOutOfRangeException.ThrowIfNegative(inputs.LeadTimeWeeks);
        ArgumentOutOfRangeException.ThrowIfNegative(inputs.ReviewWeeks);
        ArgumentOutOfRangeException.ThrowIfNegative(inputs.Sigma);
        var z = Z(inputs.ServiceLevel);
        var computed = z * inputs.Sigma * Math.Sqrt(inputs.LeadTimeWeeks + inputs.ReviewWeeks);
        var (safetyStock, source) = inputs.PlannerSafetyStock is { } planner
            ? (planner, SafetyStockSource.Planner)
            : (computed, SafetyStockSource.Computed);

        var R = inputs.ReviewWeeks;
        var L = inputs.LeadTimeWeeks;
        var baseOverReview = Sum(inputs.BaseForecast, 0, R);
        var leadTimeBuffer = Sum(inputs.BaseForecast, R, L);
        var maintenanceOverCover = Sum(inputs.MaintenanceForecast, 0, R + L);
        var demandOverLead = Sum(inputs.BaseForecast, 0, L) + Sum(inputs.MaintenanceForecast, 0, L);
        var firstWeek = inputs.BaseForecast.Count > 0 ? inputs.BaseForecast[0] : 0;
        var meanWeekly = L > 0 ? demandOverLead / L : firstWeek;
        return new PlanFigures(baseOverReview, maintenanceOverCover, leadTimeBuffer, safetyStock, source, meanWeekly, (meanWeekly * L) + safetyStock, z);
    }

    /// <summary>The quantity over <paramref name="length"/> weeks from week <paramref name="start"/>, fractions pro rata.</summary>
    public static double Sum(IReadOnlyList<double> weekly, double start, double length)
    {
        ArgumentNullException.ThrowIfNull(weekly);
        var end = start + length;
        var total = 0.0;
        for (var week = (int)Math.Floor(start); week < Math.Ceiling(end) && week < weekly.Count; week++)
        {
            var overlap = Math.Min(end, week + 1) - Math.Max(start, week);
            if (overlap > 0)
            {
                total += weekly[week] * overlap;
            }
        }

        return total;
    }

    /// <summary>
    /// z for a service level, the standard normal quantile (Acklam's rational approximation, relative error below 1.2e-9):
    /// 95 % gives 1.645. The quantile exists for every level in (0, 1), but at or below 50 % it is zero or negative, which would
    /// mean no or a negative safety stock, so a safety-stock level is refused there.
    /// </summary>
    public static double Z(double serviceLevel)
    {
        if (serviceLevel is <= 0.5 or >= 1)
        {
            throw new ArgumentOutOfRangeException(nameof(serviceLevel), serviceLevel, "A safety-stock service level lies above 50 % (below it z, and the safety stock, would be negative) and below 100 %.");
        }

        // Coefficients of P. J. Acklam's algorithm, written out so the domain keeps no compiler-generated data types.
        const double High = 1 - 0.02425;
        if (serviceLevel <= High)
        {
            var q = serviceLevel - 0.5;
            var r = q * q;
            var numerator = ((((((-3.969683028665376e+01 * r) + 2.209460984245205e+02) * r) - 2.759285104469687e+02) * r + 1.383577518672690e+02) * r
                             - 3.066479806614716e+01) * r + 2.506628277459239e+00;
            var denominator = ((((((-5.447609879822406e+01 * r) + 1.615858368580409e+02) * r) - 1.556989798598866e+02) * r + 6.680131188771972e+01) * r
                               - 1.328068155288572e+01) * r + 1;
            return numerator * q / denominator;
        }

        var t = Math.Sqrt(-2 * Math.Log(1 - serviceLevel));
        var tailNumerator = ((((((-7.784894002430293e-03 * t) - 3.223964580411365e-01) * t) - 2.400758277161838e+00) * t - 2.549732539343734e+00) * t
                             + 4.374664141464968e+00) * t + 2.938163982698783e+00;
        var tailDenominator = (((((7.784695709041462e-03 * t) + 3.224671290700398e-01) * t) + 2.445134137142996e+00) * t + 3.754408661907416e+00) * t + 1;
        return -tailNumerator / tailDenominator;
    }
}
