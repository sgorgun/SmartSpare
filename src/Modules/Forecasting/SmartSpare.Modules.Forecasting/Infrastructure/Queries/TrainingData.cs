using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Forecasting.Domain.Forecasting;
using SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Queries;

/// <summary>One series for training: a hub x demand key with its weekly statistical demand (sale + repair) and descriptors.</summary>
internal sealed record TrainingSeries(short WarehouseId, long GroupId, string Hub, string Brand, string Category, double[] Weekly);

/// <summary>The weeks of a training: <see cref="Weeks"/> complete ISO weeks from <see cref="FirstWeek"/> (a Monday).</summary>
internal sealed record TrainingWindow(DateOnly FirstWeek, int Weeks)
{
    /// <summary>The 104 complete weeks before the week of <paramref name="now"/> in Europe/Vilnius.</summary>
    public static TrainingWindow EndingBefore(DateTimeOffset now, int weeks = 104)
    {
        var local = TimeZoneInfo.ConvertTime(now, TimeZoneInfo.FindSystemTimeZoneById("Europe/Vilnius"));
        var today = DateOnly.FromDateTime(local.DateTime);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        return new TrainingWindow(monday.AddDays(-7 * weeks), weeks);
    }

    public DateOnly WeekStart(int index) => FirstWeek.AddDays(7 * index);

    /// <summary>Where the first week lies in the year: 0 for ISO week 1 (the season position of the features).</summary>
    public int FirstSeasonPosition => (ISOWeek.GetWeekOfYear(FirstWeek.ToDateTime(TimeOnly.MinValue)) - 1) % 52;
}

/// <summary>
/// Reads the training data from Forecasting's own copies only (ADR 0034 decision 1): the statistical demand of each week,
/// sale + repair (planned kits are the maintenance projection's), pooled by the demand key (a superseded part's demand moves
/// to its successor times the factor; an interchangeable group is one series), per active hub. A part without a key row is
/// its own series.
/// </summary>
internal static class TrainingData
{
    public static async Task<IReadOnlyList<TrainingSeries>> LoadAsync(ForecastingDbContext db, TrainingWindow window, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        ArgumentNullException.ThrowIfNull(window);
        var rows = await db.Database.SqlQueryRaw<WeekRow>(
                """
                SELECT c.warehouse_id, coalesce(k.group_id, c.part_id) AS group_id, (c.week_start - @first) / 7 AS week_index,
                       sum((c.sale_qty + c.repair_qty) * coalesce(k.factor, 1))::float8 AS quantity
                FROM forecast.demand_week_copy c
                LEFT JOIN forecast.demand_key_copy k ON k.part_id = c.part_id
                LEFT JOIN forecast.warehouse_copy w ON w.warehouse_id = c.warehouse_id
                WHERE c.week_start >= @first AND c.week_start < @first + 7 * @weeks AND NOT coalesce(w.is_archived, false)
                GROUP BY 1, 2, 3
                HAVING sum(c.sale_qty + c.repair_qty) > 0
                ORDER BY 1, 2, 3
                """,
                new NpgsqlParameter<DateOnly>("first", window.FirstWeek), new NpgsqlParameter<int>("weeks", window.Weeks))
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var meta = await db.Database.SqlQueryRaw<MetaRow>(
                """
                SELECT DISTINCT s.warehouse_id, s.group_id, coalesce(w.code, s.warehouse_id::text) AS hub, coalesce(p.brand_code, 'UNKNOWN') AS brand,
                       coalesce(p.category_code, 'UNKNOWN') AS category
                FROM unnest(@warehouses, @groups) AS s (warehouse_id, group_id)
                LEFT JOIN forecast.warehouse_copy w ON w.warehouse_id = s.warehouse_id
                LEFT JOIN forecast.part_snapshot p ON p.part_id = s.group_id
                """,
                new NpgsqlParameter<short[]>("warehouses", [.. rows.Select(r => r.WarehouseId)]),
                new NpgsqlParameter<long[]>("groups", [.. rows.Select(r => r.GroupId)]))
            .ToDictionaryAsync(m => (m.WarehouseId, m.GroupId), cancellationToken).ConfigureAwait(false);

        return
        [
            .. rows.GroupBy(r => (r.WarehouseId, r.GroupId)).OrderBy(g => g.Key.WarehouseId).ThenBy(g => g.Key.GroupId).Select(g =>
            {
                var weekly = new double[window.Weeks];
                foreach (var row in g)
                {
                    weekly[row.WeekIndex] = row.Quantity;
                }

                var m = meta[g.Key];
                return new TrainingSeries(g.Key.WarehouseId, g.Key.GroupId, m.Hub, m.Brand, m.Category, weekly);
            }),
        ];
    }

    internal sealed record WeekRow(short WarehouseId, long GroupId, int WeekIndex, double Quantity);

    /// <summary>The agricultural calendar (<c>ref.agro_calendar_week</c>, platform reference data) for the calendar features.</summary>
    public static async Task<AgroCalendar> LoadCalendarAsync(ForecastingDbContext db, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(db);
        var weeks = await db.Database.SqlQueryRaw<CalendarRow>(
                "SELECT iso_week::int AS iso_week, season_phase_code AS phase, seasonal_weight::float8 AS weight FROM ref.agro_calendar_week ORDER BY iso_week")
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        return new AgroCalendar(weeks.Select(w => new AgroCalendarWeek(w.IsoWeek, w.Phase, w.Weight)));
    }

    internal sealed record MetaRow(short WarehouseId, long GroupId, string Hub, string Brand, string Category);

    internal sealed record CalendarRow(int IsoWeek, string Phase, double Weight);
}
