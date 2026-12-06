using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.MigrationRunner;

/// <summary>
/// Which databases one run migrates (ADR 0020 §3). Without a module: all, in catalogue order. With <c>--module</c>:
/// the Platform, then that module, and only once no module earlier in the catalogue has pending migrations, so
/// per-service deployments can't apply changes out of order. Several services deploy in parallel after one push, so an
/// earlier module's migrations may still be on their way through that module's own deployment: the run waits for them,
/// polling, up to a timeout, and then refuses (ADR 0020 amendment, STAGE_8_PLAN 12.1 F26).
/// </summary>
public static class MigrationScope
{
    /// <summary>How often a waiting run checks the earlier modules again.</summary>
    public static readonly TimeSpan Poll = TimeSpan.FromSeconds(15);

    /// <param name="databases">The catalogue, in order.</param>
    /// <param name="module">The module of a service's deployment, or null for every database.</param>
    /// <param name="pendingMigrations">The pending migrations of a database.</param>
    /// <param name="timeout">How long to wait for earlier modules; zero (the default) refuses at once.</param>
    /// <param name="delay">Waits between two checks (<see cref="Task.Delay(TimeSpan)"/> in the runner).</param>
    /// <param name="waiting">Called with the earlier modules still pending before each wait.</param>
    public static async Task<IReadOnlyList<IModuleDatabase>> SelectAsync(
        IReadOnlyList<IModuleDatabase> databases,
        string? module,
        Func<IModuleDatabase, Task<IReadOnlyList<string>>> pendingMigrations,
        TimeSpan timeout = default,
        Func<TimeSpan, Task>? delay = null,
        Action<string>? waiting = null)
    {
        ArgumentNullException.ThrowIfNull(databases);
        ArgumentNullException.ThrowIfNull(pendingMigrations);
        if (string.IsNullOrWhiteSpace(module))
        {
            return databases;
        }

        var index = -1;
        for (var i = 0; i < databases.Count; i++)
        {
            if (string.Equals(databases[i].Name, module, StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        if (index < 0)
        {
            throw new InvalidOperationException(
                $"Unknown module '{module}'. Known: {string.Join(", ", databases.Select(d => d.Name))}.");
        }

        if (index == 0)
        {
            return [databases[0]];
        }

        // The Platform (index 0) is migrated by this run; every module between it and the target must be up to date.
        var checks = timeout > TimeSpan.Zero ? (int)Math.Ceiling(timeout / Poll) : 0;
        for (var check = 0; check < checks; check++)
        {
            var pending = await BehindAsync(databases, index, pendingMigrations).ConfigureAwait(false);
            if (pending.Count == 0)
            {
                return [databases[0], databases[index]];
            }

            waiting?.Invoke(string.Join(", ", pending));
            await (delay ?? Task.Delay)(Poll).ConfigureAwait(false);
        }

        var behind = await BehindAsync(databases, index, pendingMigrations).ConfigureAwait(false);
        if (behind.Count == 0)
        {
            return [databases[0], databases[index]];
        }

        var waited = checks > 0 ? $" after waiting {timeout.TotalMinutes:0.#} minutes" : string.Empty;
        throw new InvalidOperationException(
            $"Refusing to migrate '{databases[index].Name}' before earlier modules{waited}: {string.Join(", ", behind)}. "
            + "Run their migrations first, or run without --module.");
    }

    private static async Task<List<string>> BehindAsync(
        IReadOnlyList<IModuleDatabase> databases, int index, Func<IModuleDatabase, Task<IReadOnlyList<string>>> pendingMigrations)
    {
        var behind = new List<string>();
        for (var i = 1; i < index; i++)
        {
            var pending = await pendingMigrations(databases[i]).ConfigureAwait(false);
            if (pending.Count > 0)
            {
                behind.Add($"{databases[i].Name} ({pending.Count} pending)");
            }
        }

        return behind;
    }
}
