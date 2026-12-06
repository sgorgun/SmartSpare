using System.Globalization;

namespace SmartSpare.Modules.Forecasting.Domain.Forecasting;

/// <summary>
/// Why a forecast run skipped a series or served it otherwise than the training decided (STAGE_8_PLAN 15.8); stored with the
/// run in <c>forecast.run_issue</c> under <see cref="RunInputCheck.Code"/>.
/// </summary>
internal enum RunIssueCode
{
    /// <summary>A week of the series has a negative quantity.</summary>
    NegativeQuantity,

    /// <summary>A week of the series has no quantity (not a number).</summary>
    MissingQuantity,

    /// <summary>The series has no demand in the window.</summary>
    EmptySeries,

    /// <summary>The series' hub is not in Forecasting's warehouse copy.</summary>
    UnknownHub,

    /// <summary>A part with demand in the series is not in Forecasting's part copy.</summary>
    UnknownPart,

    /// <summary>The series' demand key points to a part that is not in Forecasting's part copy.</summary>
    UnknownKeyPart,

    /// <summary>The model file is missing or fails its hash check: the series it would serve take their best baseline.</summary>
    ModelUnavailable,
}

/// <summary>One finding of a run's input check, or the model fallback; the ids say where, the detail says what in plain words.</summary>
internal sealed record RunIssue(RunIssueCode Code, short? WarehouseId, long? PartId, long? GroupId, string Detail);

/// <summary>
/// One series as the run reads it: the hub, the demand key (the part every member's demand pools into, ADR 0027), the weekly
/// statistical demand and the parts with demand in it.
/// </summary>
internal sealed record RunSeriesInput(short WarehouseId, long GroupId, IReadOnlyList<double> Weekly, IReadOnlyCollection<long> Members);

/// <summary>What the run's input check found: the issues, and the indexes of the series to skip.</summary>
internal sealed record RunInputFindings(IReadOnlyList<RunIssue> Issues, IReadOnlySet<int> Skipped);

/// <summary>
/// The forecast run's input check (STAGE_8_PLAN 15.8): a series with an invalid week, no demand, a hub or a part that
/// Forecasting's copies do not know, or a demand key that points to an unknown part is skipped and listed with a code, so one
/// bad series never stops the run and never reaches a plan. Each series is reported under its first failing rule, in the
/// order of <see cref="RunIssueCode"/>, except that every unknown member part is listed. The check runs on the run's side only:
/// the loader shared with the training stays as it is, so the training data never change (ADR 0034 amendment 5).
/// </summary>
internal static class RunInputCheck
{
    /// <summary>The stored code of an issue (<c>forecast.run_issue.code</c>).</summary>
    public static string Code(RunIssueCode code) => code switch
    {
        RunIssueCode.NegativeQuantity => "NEGATIVE_QUANTITY",
        RunIssueCode.MissingQuantity => "MISSING_QUANTITY",
        RunIssueCode.EmptySeries => "EMPTY_SERIES",
        RunIssueCode.UnknownHub => "UNKNOWN_HUB",
        RunIssueCode.UnknownPart => "UNKNOWN_PART",
        RunIssueCode.UnknownKeyPart => "UNKNOWN_KEY_PART",
        RunIssueCode.ModelUnavailable => "MODEL_UNAVAILABLE",
        _ => throw new ArgumentOutOfRangeException(nameof(code), code, "Unknown run issue code."),
    };

    /// <summary>Checks every series against the hubs and parts Forecasting's copies know.</summary>
    public static RunInputFindings Check(IReadOnlyList<RunSeriesInput> series, IReadOnlySet<short> knownHubs, IReadOnlySet<long> knownParts)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(knownHubs);
        ArgumentNullException.ThrowIfNull(knownParts);
        var issues = new List<RunIssue>();
        var skipped = new HashSet<int>();
        for (var i = 0; i < series.Count; i++)
        {
            var found = Issues(series[i], knownHubs, knownParts);
            if (found.Count > 0)
            {
                issues.AddRange(found);
                skipped.Add(i);
            }
        }

        return new RunInputFindings(issues, skipped);
    }

    private static List<RunIssue> Issues(RunSeriesInput s, IReadOnlySet<short> knownHubs, IReadOnlySet<long> knownParts)
    {
        var where = string.Create(CultureInfo.InvariantCulture, $"hub {s.WarehouseId}, demand key {s.GroupId}");
        if (WeekWhere(s.Weekly, q => q < 0) is { } negative)
        {
            return [Issue(RunIssueCode.NegativeQuantity, s, null, string.Create(CultureInfo.InvariantCulture, $"Week {negative + 1} of {where} has a negative quantity ({s.Weekly[negative]}); the series is skipped."))];
        }

        if (WeekWhere(s.Weekly, double.IsNaN) is { } missing)
        {
            return [Issue(RunIssueCode.MissingQuantity, s, null, string.Create(CultureInfo.InvariantCulture, $"Week {missing + 1} of {where} has no quantity; the series is skipped."))];
        }

        if (!s.Weekly.Any(q => q > 0))
        {
            return [Issue(RunIssueCode.EmptySeries, s, null, $"The series of {where} has no demand in the window; it is skipped.")];
        }

        if (!knownHubs.Contains(s.WarehouseId))
        {
            return [Issue(RunIssueCode.UnknownHub, s, null, $"Hub {s.WarehouseId} is not in Forecasting's warehouse copy; the series of {where} is skipped until the hub's event arrives.")];
        }

        var unknown = s.Members.Where(p => !knownParts.Contains(p)).Order().Select(p =>
            Issue(RunIssueCode.UnknownPart, s, p, string.Create(CultureInfo.InvariantCulture, $"Part {p} has demand at hub {s.WarehouseId} but is not in Forecasting's part copy; the series of {where} is skipped until the part's event arrives."))).ToList();
        if (!knownParts.Contains(s.GroupId) && !s.Members.Contains(s.GroupId))
        {
            unknown.Add(Issue(RunIssueCode.UnknownKeyPart, s, s.GroupId, string.Create(CultureInfo.InvariantCulture, $"The demand key of {where} points to part {s.GroupId}, which is not in Forecasting's part copy; the series is skipped.")));
        }

        return unknown;
    }

    private static RunIssue Issue(RunIssueCode code, RunSeriesInput s, long? partId, string detail) => new(code, s.WarehouseId, partId, s.GroupId, detail);

    private static int? WeekWhere(IReadOnlyList<double> weekly, Func<double, bool> test)
    {
        for (var w = 0; w < weekly.Count; w++)
        {
            if (test(weekly[w]))
            {
                return w;
            }
        }

        return null;
    }
}
