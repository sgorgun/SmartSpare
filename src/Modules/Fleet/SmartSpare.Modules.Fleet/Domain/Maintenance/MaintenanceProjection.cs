namespace SmartSpare.Modules.Fleet.Domain.Maintenance;

/// <summary>A service a plan is projected to fall due: the day, the engine-hour threshold, and which interval gives it.</summary>
internal sealed record MaintenanceOccurrence(DateOnly DueOn, decimal Threshold, MaintenanceDueTrigger Trigger);

/// <summary>
/// The maintenance projection (STAGE_8_PLAN 2.3, PR 8g1b1): every service a plan on a machine is projected to fall due before a
/// horizon end, not only the next one. Pure, on the same inputs as <see cref="MaintenanceDueCalculator"/>, whose due date is
/// the first occurrence (so it agrees with <c>fleet.fn_maintenance_due</c>).
/// <list type="bullet">
/// <item>By hours: threshold D + k·E is reached at t_last + ⌈(D + k·E − h) / u⌉ days at the usage rate u.</item>
/// <item>By calendar: every M months from the anchor of <see cref="MaintenanceDueCalculator.CalendarDate"/>.</item>
/// <item>Whichever comes first is the next service. Its visit happens on its day, or at <c>asOf</c> when it is already overdue;
/// it moves the calendar anchor to the visit, and it serves the engine-hour threshold too when the machine is within
/// <see cref="MaintenanceDueCalculator.DraftingHorizonHours"/> of it then (the horizon that drafts an order, US05). So one
/// visit is never counted twice for a plan with both intervals.</item>
/// <item>An open service order of the plan already serves the next threshold (it counts in L) and the next calendar date;
/// its kit travels separately as open-order demand, so nothing is counted twice.</item>
/// </list>
/// </summary>
internal static class MaintenanceProjection
{
    /// <summary>A safety bound: no plan falls due more often than this within one horizon.</summary>
    public const int MaxOccurrences = 260;

    public static IReadOnlyList<MaintenanceOccurrence> ProjectOccurrences(MaintenanceDueInput input, DateOnly asOf, DateOnly horizonEnd)
    {
        ArgumentNullException.ThrowIfNull(input);
        var e = MaintenanceDueCalculator.EffectiveInterval(input.IntervalHours, input.ConditionFactor);
        var threshold = MaintenanceDueCalculator.NextThreshold(e, input.CurrentHours, input.FirstReadingHours, input.LastServedThreshold);
        var usage = UsageRate.From(input.Readings);
        var lastReadOn = input.Readings.Count > 0 ? DateOnly.FromDateTime(input.Readings[^1].ReadAt.UtcDateTime) : (DateOnly?)null;
        var calendar = MaintenanceDueCalculator.CalendarDate(input.IntervalMonths, input.LastCompletedOn, input.CommissionedOn, input.Readings);
        if (input.OpenOrderThreshold is not null && calendar is { } served && input.IntervalMonths is { } months)
        {
            calendar = served.AddMonths(months);
        }

        var occurrences = new List<MaintenanceOccurrence>();
        while (occurrences.Count < MaxOccurrences)
        {
            var byHours = MaintenanceDueCalculator.ProjectedDate(threshold - input.CurrentHours, usage, lastReadOn);
            var (next, trigger) = (byHours, calendar) switch
            {
                ({ } h, { } c) => c < h ? (c, MaintenanceDueTrigger.Calendar) : (h, MaintenanceDueTrigger.EngineHours),
                (null, { } c) => (c, MaintenanceDueTrigger.Calendar),
                ({ } h, null) => (h, MaintenanceDueTrigger.EngineHours),
                _ => (DateOnly.MaxValue, MaintenanceDueTrigger.EngineHours),
            };
            if (next >= horizonEnd)
            {
                break;
            }

            occurrences.Add(new MaintenanceOccurrence(next, threshold, trigger));
            var visit = next < asOf ? asOf : next;
            if (trigger == MaintenanceDueTrigger.EngineHours
                || HoursOn(visit, input.CurrentHours, usage, lastReadOn) >= threshold - MaintenanceDueCalculator.DraftingHorizonHours)
            {
                threshold += e;
            }

            calendar = input.IntervalMonths is { } m ? visit.AddMonths(m) : null;
        }

        return occurrences;
    }

    /// <summary>The engine hours a machine is expected to show on a day: the last reading plus the usage since (at least the reading).</summary>
    private static decimal HoursOn(DateOnly day, decimal currentHours, UsageRate usage, DateOnly? lastReadOn) =>
        lastReadOn is { } last && usage.HoursPerDay is { } u && u > 0 && day > last ? currentHours + (u * (day.DayNumber - last.DayNumber)) : currentHours;

    /// <summary>
    /// How many services a plan fell due between two days (the due events of the attach rate, 14.3): the engine-hour thresholds
    /// crossed between the hours read by <paramref name="from"/> and by <paramref name="to"/>, or the calendar intervals that
    /// ended in the window if those are more (a visit serves both, so the larger count, not the sum).
    /// </summary>
    public static int DueEventsBetween(MaintenanceDueInput input, DateOnly from, DateOnly to)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (to <= from)
        {
            return 0;
        }

        var e = MaintenanceDueCalculator.EffectiveInterval(input.IntervalHours, input.ConditionFactor);
        var atStart = HoursBy(input.Readings, from);
        var atEnd = HoursBy(input.Readings, to);
        var byHours = atStart is { } s && atEnd is { } t ? (int)Math.Max(0, Math.Floor(t / e) - Math.Floor(s / e)) : 0;

        var byCalendar = 0;
        if (input.IntervalMonths is { } months && (input.CommissionedOn ?? FirstReadOn(input.Readings)) is { } anchor)
        {
            for (var due = anchor.AddMonths(months); due <= to && byCalendar <= MaxOccurrences; due = due.AddMonths(months))
            {
                byCalendar += due > from ? 1 : 0;
            }
        }

        return Math.Max(byHours, byCalendar);
    }

    /// <summary>The engine hours of the latest reading on or before <paramref name="day"/>; null without one.</summary>
    private static decimal? HoursBy(IReadOnlyList<ReadingPoint> readings, DateOnly day)
    {
        decimal? hours = null;
        foreach (var r in readings)
        {
            if (DateOnly.FromDateTime(r.ReadAt.UtcDateTime) > day)
            {
                break;
            }

            hours = r.Hours;
        }

        return hours;
    }

    private static DateOnly? FirstReadOn(IReadOnlyList<ReadingPoint> readings) =>
        readings.Count > 0 ? DateOnly.FromDateTime(readings[0].ReadAt.UtcDateTime) : null;
}

/// <summary>
/// The attach rate of 14.3 (ADR 0034 amendment 2): not every due service becomes an order at the dealer. Per brand × machine type,
/// completed planned orders / due events over the 52 weeks before the snapshot, capped at 1; a group with fewer than
/// <see cref="MinimumDueEvents"/> due events takes the overall rate, and with fewer than that in the whole fleet the rate is 1
/// (uncalibrated). Open orders keep rate 1.
/// </summary>
internal static class AttachRate
{
    public const int MinimumDueEvents = 20;

    /// <summary>The window the rate is measured over.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromDays(7 * 52);

    /// <summary>The rate of every group, and the overall rate the thin groups and unknown groups take.</summary>
    public static (IReadOnlyDictionary<TGroup, decimal> ByGroup, decimal Overall) Calculate<TGroup>(
        IReadOnlyDictionary<TGroup, (int DueEvents, int Completed)> groups)
        where TGroup : notnull
    {
        ArgumentNullException.ThrowIfNull(groups);
        var due = groups.Values.Sum(g => g.DueEvents);
        var overall = due >= MinimumDueEvents ? Rate(groups.Values.Sum(g => g.Completed), due) : 1m;
        var byGroup = groups.ToDictionary(g => g.Key, g => g.Value.DueEvents >= MinimumDueEvents ? Rate(g.Value.Completed, g.Value.DueEvents) : overall);
        return (byGroup, overall);
    }

    private static decimal Rate(int completed, int due) => Math.Min(1m, decimal.Round((decimal)completed / due, 4, MidpointRounding.AwayFromZero));
}
