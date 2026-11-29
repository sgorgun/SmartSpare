using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartSpare.Modules.Fleet.Infrastructure.Persistence;

namespace SmartSpare.Modules.Fleet.Infrastructure.Queries;

/// <summary>
/// What still uses a customer (PR 7l1b), from <c>fleet.customer_archive_reasons</c>, the function the archive trigger
/// calls too, so the API and the database refuse for the same reasons (SS501).
/// </summary>
internal static class CustomerArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(FleetDbContext db, long customerId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT fleet.customer_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<long>("id", customerId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}

/// <summary>The SQL behind customers' personal data that EF cannot express (STAGE_7_PLAN 14.5).</summary>
internal sealed class CustomerFunctions(FleetDbContext db)
{
    /// <summary>
    /// Erases a customer's name and ERP hash through <c>fleet.anonymise_customer</c> (SECURITY DEFINER, permission
    /// Fleet.Customer.Anonymise, idempotent); the row, its code and its machines stay for history.
    /// </summary>
    public Task AnonymiseAsync(long customerId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT fleet.anonymise_customer(@id)", [new NpgsqlParameter<long>("id", customerId)], cancellationToken);
}

/// <summary>
/// What still uses a machine model (PR 7l2a), from <c>fleet.machine_model_archive_reasons</c>, the function the archive
/// trigger calls too (SS501).
/// </summary>
internal static class MachineModelArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(FleetDbContext db, int modelId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT fleet.machine_model_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<int>("id", modelId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}

/// <summary>
/// What still uses a machine (PR 7l2b), from <c>fleet.machine_archive_reasons</c>, the function the archive trigger calls
/// too (SS501): open service orders.
/// </summary>
internal static class MachineArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(FleetDbContext db, long machineId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT fleet.machine_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<long>("id", machineId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}

/// <summary>
/// What still uses a service work (PR 7m1), from <c>fleet.service_work_archive_reasons</c>, the function the archive
/// trigger calls too (SS501).
/// </summary>
internal static class ServiceWorkArchiveReasons
{
    public static async Task<IReadOnlyList<string>> LoadAsync(FleetDbContext db, int serviceWorkId, CancellationToken cancellationToken) =>
        (await db.Database.SqlQueryRaw<string[]>(
                "SELECT fleet.service_work_archive_reasons(@id) AS \"Value\"", new NpgsqlParameter<int>("id", serviceWorkId))
            .SingleAsync(cancellationToken).ConfigureAwait(false)) ?? [];
}
