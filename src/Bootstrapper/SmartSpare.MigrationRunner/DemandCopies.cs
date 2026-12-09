using System.Globalization;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace SmartSpare.MigrationRunner;

/// <summary>
/// How far Forecasting's demand copy is behind what Inventory published, per hub x ISO week (STAGE_10_PLAN R14).
/// </summary>
/// <param name="Published">Hub x weeks Inventory has published at least once (revision above 0).</param>
/// <param name="Applied">Of those, the ones whose newest published revision Forecasting has applied.</param>
/// <param name="Dirty">Hub x weeks with a change Inventory has not published yet.</param>
/// <param name="CopyRows">Rows of <c>forecast.demand_week_copy</c> (hub x week x part).</param>
/// <param name="LastApplied">When Forecasting last applied a week; null if never.</param>
/// <param name="AppliedSince">Hub x weeks Forecasting applied after the given moment (none given: 0).</param>
public sealed record DemandCopyState(long Published, long Applied, long Dirty, long CopyRows, DateTimeOffset? LastApplied, long AppliedSince)
{
    /// <summary>Published weeks Forecasting has not applied yet.</summary>
    public long Missing => Published - Applied;

    /// <summary>Every change is published and every published week is applied: the copy matches Inventory.</summary>
    public bool Complete => Missing == 0 && Dirty == 0;

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"published {Published} hub-weeks, applied {Applied}, missing {Missing}, unpublished changes {Dirty}, copy rows {CopyRows}, last applied {LastApplied:O}, applied since the given moment {AppliedSince}");
}

/// <summary>
/// The <c>demand-copies</c> command (STAGE_10_PLAN R14): compares <c>inventory.demand_week_publication</c> with
/// <c>forecast.demand_week_revision</c>, which <c>forecast.apply_demand_week</c> writes for every event it applies. Read only;
/// it runs as the migrator, the one login that reads both schemas, as the demo decisions do. With a wait it polls until the
/// copy is complete or the time is up, so a demo rebuild trains only on complete copies.
/// </summary>
public static partial class DemandCopies
{
    public const string Command = "demand-copies";

    private const string Query =
        """
        SELECT count(*) FILTER (WHERE p.revision > 0),
               count(*) FILTER (WHERE p.revision > 0 AND r.revision >= p.revision),
               count(*) FILTER (WHERE p.dirty_since IS NOT NULL),
               (SELECT count(*) FROM forecast.demand_week_copy),
               (SELECT max(applied_at) FROM forecast.demand_week_revision),
               (SELECT count(*) FROM forecast.demand_week_revision WHERE @since IS NOT NULL AND applied_at > @since)
        FROM inventory.demand_week_publication p
        LEFT JOIN forecast.demand_week_revision r ON r.warehouse_id = p.warehouse_id AND r.week_start = p.week_start
        """;

    /// <summary>The copy's state now; <paramref name="since"/> counts the weeks applied after that moment.</summary>
    public static async Task<DemandCopyState> ReadAsync(string connectionString, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        var connection = new NpgsqlConnection(connectionString);
        await using (connection.ConfigureAwait(false))
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var command = new NpgsqlCommand(Query, connection);
            await using (command.ConfigureAwait(false))
            {
                command.Parameters.Add(new NpgsqlParameter("since", NpgsqlTypes.NpgsqlDbType.TimestampTz) { Value = (object?)since ?? DBNull.Value });
                var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                await using (reader.ConfigureAwait(false))
                {
                    await reader.ReadAsync(cancellationToken).ConfigureAwait(false);
                    return new DemandCopyState(
                        reader.GetInt64(0), reader.GetInt64(1), reader.GetInt64(2), reader.GetInt64(3),
                        reader.IsDBNull(4) ? null : reader.GetFieldValue<DateTimeOffset>(4), reader.GetInt64(5));
                }
            }
        }
    }

    /// <summary>
    /// Reads the state, and with a positive <paramref name="wait"/> reads it again every <paramref name="poll"/> until it is
    /// complete or the wait is over. Logs every reading; true when the last one was complete.
    /// </summary>
    public static async Task<bool> CheckAsync(
        Func<CancellationToken, Task<DemandCopyState>> read, TimeSpan wait, TimeSpan poll, TimeProvider clock, ILogger logger, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(read);
        ArgumentNullException.ThrowIfNull(clock);
        var until = clock.GetUtcNow() + wait;
        while (true)
        {
            var state = await read(cancellationToken).ConfigureAwait(false);
            LogState(logger, state, state.Complete);
            if (state.Complete || clock.GetUtcNow() >= until)
            {
                return state.Complete;
            }

            await Task.Delay(poll, clock, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// The options: <c>--wait &lt;seconds&gt;</c> (0 reads once) and <c>--since &lt;ISO 8601 time&gt;</c>. Null and an error
    /// message when an option is malformed.
    /// </summary>
    public static (TimeSpan Wait, DateTimeOffset? Since, string? Error) ParseOptions(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        var wait = TimeSpan.Zero;
        DateTimeOffset? since = null;
        var waitAt = IndexOf(args, "--wait");
        if (waitAt >= 0)
        {
            if (waitAt + 1 >= args.Count || !int.TryParse(args[waitAt + 1], NumberStyles.None, CultureInfo.InvariantCulture, out var seconds))
            {
                return (wait, since, "--wait needs a number of seconds.");
            }

            wait = TimeSpan.FromSeconds(seconds);
        }

        var sinceAt = IndexOf(args, "--since");
        if (sinceAt >= 0)
        {
            if (sinceAt + 1 >= args.Count || !DateTimeOffset.TryParse(args[sinceAt + 1], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
            {
                return (wait, since, "--since needs a time, for example 2026-12-09T19:07:00Z.");
            }

            since = at;
        }

        return (wait, since, null);
    }

    private static int IndexOf(IReadOnlyList<string> args, string option)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (string.Equals(args[i], option, StringComparison.Ordinal))
            {
                return i;
            }
        }

        return -1;
    }

    [LoggerMessage(EventId = 9101, Level = LogLevel.Information, Message = "Demand copies: {State}; complete: {Complete}.")]
    private static partial void LogState(ILogger logger, DemandCopyState state, bool complete);
}
