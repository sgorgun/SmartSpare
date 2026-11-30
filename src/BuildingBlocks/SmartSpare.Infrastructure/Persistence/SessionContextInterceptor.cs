using System.Data.Common;
using System.Globalization;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace SmartSpare.Infrastructure.Persistence;

/// <summary>
/// Authenticated user of the current HTTP request or job. In a host it is <see cref="ClaimsCurrentUser"/>, which reads the
/// claims of whichever scheme authenticated the request (cookie or internal token, ADR 0016); without a request
/// (background jobs, the outbox dispatcher) there is no user.
/// </summary>
public interface ICurrentUser
{
    Guid? UserId { get; }

    /// <summary>Optional business justification for the audit trail (e.g. reason of a manual override).</summary>
    string? Reason { get; }

    /// <summary>Role codes of the user (<c>role</c> claims); empty without a user.</summary>
    IReadOnlyCollection<string> Roles { get; }

    /// <summary>Hubs the user may write at (<c>ss:warehouse</c> claims, ADR 0026); empty without a hub.</summary>
    IReadOnlyCollection<short> WarehouseIds { get; }

    /// <summary>Permissions of the user (<c>ss:perm</c> claims, ADR 0028); empty without a user.</summary>
    IReadOnlyCollection<string> Permissions => [];

    /// <summary>Brands the user manages (<c>ss:brand</c> claims, the data scope of brand-scoped actions); empty without any.</summary>
    IReadOnlyCollection<short> BrandIds => [];
}

/// <summary>No user: background jobs, and every process that serves no requests.</summary>
internal sealed class NoCurrentUser : ICurrentUser
{
    public Guid? UserId => null;

    public string? Reason => null;

    public IReadOnlyCollection<string> Roles => [];

    public IReadOnlyCollection<short> WarehouseIds => [];
}

/// <summary>
/// The named system user that background jobs act as (ADR 0024): their writes are attributed to it in the audit trail and
/// the actor columns, with the reason <c>job:&lt;name&gt;</c>, and it has no roles. A well-known id, not a database row:
/// actor columns carry no foreign keys (MODULE_MAPPING 2.1), and screens show it as "System".
/// </summary>
public static class SystemUser
{
    public static readonly Guid Id = Guid.Parse("00000000-0000-4000-8000-00000000f001");

    public const string Name = "System";
}

/// <summary>
/// Overrides <see cref="ICurrentUser"/> for one scope of work done on behalf of a user who is not (yet) the
/// request's principal. Sign-in uses it: failed-attempt counters, lockouts and rehashes are written while the user
/// is signing in, so the audit must name that user, with the reason <c>sign-in</c> (STAGE_3_PLAN section 2.2).
/// Registered per DI scope; <see cref="ActAs"/> returns a handle that ends the override.
/// </summary>
public sealed class ActingUser
{
    private (Guid UserId, string Reason)? _current;

    internal Guid? UserId => _current?.UserId;

    internal string? Reason => _current?.Reason;

    internal bool IsSet => _current is not null;

    public IDisposable ActAs(Guid userId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (_current is not null)
        {
            throw new InvalidOperationException("An acting user is already set in this scope.");
        }

        _current = (userId, reason);
        return new Scope(this);
    }

    private sealed class Scope(ActingUser owner) : IDisposable
    {
        public void Dispose() => owner._current = null;
    }
}

/// <summary>
/// Passes the session context to PostgreSQL at the start of every transaction of a module DbContext:
///   SELECT set_config('app.user_id', @user, true), set_config('app.reason', @reason, true),
///          set_config('app.user_roles', @roles, true), set_config('app.warehouse_ids', @warehouses, true),
///          set_config('app.user_permissions', @permissions, true), set_config('app.brand_ids', @brands, true)
/// <c>app.user_roles</c> is the comma-separated list of role codes, <c>app.warehouse_ids</c> the sorted hub ids the user may
/// write at (ADR 0026), <c>app.user_permissions</c> the permissions of the request (ADR 0028), <c>app.brand_ids</c> the
/// sorted brand ids of the user's brand scope (util.require_brand_scope, #53).
/// The third argument <c>true</c> makes the values transaction-local: they vanish at commit or
/// rollback, so a pooled connection never carries them to the next request. An empty value means
/// "none" (util.current_app_user() returns NULL, e.g. for background jobs).
/// The database reads them in the audit triggers (audit.audit_log.user_id, reason), in the role checks of
/// business functions (util.require_permission reads app.user_permissions) and in the hub checks of writes
/// (util.require_hub reads app.warehouse_ids and the hub scope permission). Commands run inside a transaction opened by the transaction decorator, so every write is
/// attributed. An <see cref="ActingUser"/> set in the scope takes precedence over <see cref="ICurrentUser"/>.
/// Trust model: MODULE_MAPPING section 3.6.
/// </summary>
public sealed class SessionContextInterceptor(ICurrentUser currentUser, ActingUser actingUser) : DbTransactionInterceptor
{
    private const string Sql =
        "SELECT set_config('app.user_id', @user, true), set_config('app.reason', @reason, true), "
        + "set_config('app.user_roles', @roles, true), set_config('app.warehouse_ids', @warehouses, true), "
        + "set_config('app.user_permissions', @permissions, true), set_config('app.brand_ids', @brands, true)";

    public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
    {
        using var command = CreateCommand(connection, result);
        command.ExecuteNonQuery();
        return result;
    }

    public override async ValueTask<DbTransaction> TransactionStartedAsync(
        DbConnection connection, TransactionEndEventData eventData, DbTransaction result, CancellationToken cancellationToken = default)
    {
        await using var command = CreateCommand(connection, result);
        await command.ExecuteNonQueryAsync(cancellationToken);
        return result;
    }

    /// <summary>Role codes (or permission names) joined with ','; a value that could break the list is left out rather than trusted.</summary>
    internal static string RolesValue(IEnumerable<string> roles) =>
        string.Join(',', roles
            .Where(r => !string.IsNullOrWhiteSpace(r) && !r.Contains(',', StringComparison.Ordinal))
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal));

    /// <summary>Hub ids (or brand ids), sorted and joined with ','.</summary>
    internal static string WarehousesValue(IEnumerable<short> warehouses) =>
        string.Join(',', warehouses.Distinct().Order().Select(w => w.ToString(CultureInfo.InvariantCulture)));

    private DbCommand CreateCommand(DbConnection connection, DbTransaction transaction)
    {
        var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = Sql;

        // A user acting during sign-in has no roles or warehouse in that transaction: sign-in calls no business function.
        var acting = actingUser.IsSet;
        AddParameter(command, "user", (acting ? actingUser.UserId : currentUser.UserId)?.ToString() ?? string.Empty);
        AddParameter(command, "reason", (acting ? actingUser.Reason : currentUser.Reason) ?? string.Empty);
        AddParameter(command, "roles", acting ? string.Empty : RolesValue(currentUser.Roles));
        AddParameter(command, "warehouses", acting ? string.Empty : WarehousesValue(currentUser.WarehouseIds));
        AddParameter(command, "permissions", acting ? string.Empty : RolesValue(currentUser.Permissions));
        AddParameter(command, "brands", acting ? string.Empty : WarehousesValue(currentUser.BrandIds));
        return command;
    }

    private static void AddParameter(DbCommand command, string name, string value)
    {
        var p = command.CreateParameter();
        p.ParameterName = name;
        p.Value = value;
        command.Parameters.Add(p);
    }
}
