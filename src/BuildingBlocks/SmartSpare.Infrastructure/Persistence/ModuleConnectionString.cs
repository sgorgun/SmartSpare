using Microsoft.EntityFrameworkCore;

namespace SmartSpare.Infrastructure.Persistence;

/// <summary>
/// The configured connection string a module's <typeparamref name="TContext"/> connects with in this scope: the application
/// login's, or inside a job's scope the jobs login's (<see cref="PersistenceRegistration.ConnectionStringFor"/>). For code that
/// opens a connection of its own beside the context, such as the forecast run's heartbeat.
/// <para>
/// Never read a connection string back from an opened connection or a DbContext (<c>Database.GetConnectionString()</c>,
/// <c>DbConnection.ConnectionString</c>): Npgsql removes the password from it once the connection is open (Persist Security
/// Info is off), so a connection opened from it fails on a login that needs a password (STAGE_8_PLAN 12.1 F31).
/// </para>
/// </summary>
public sealed class ModuleConnectionString<TContext>(string? value)
    where TContext : DbContext
{
    /// <summary>The connection string, password included; throws when none is configured.</summary>
    public string Value => value ?? throw new InvalidOperationException($"No connection string is configured for {typeof(TContext).Name}.");
}
