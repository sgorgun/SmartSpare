using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SmartSpare.Infrastructure.Jobs;
using SmartSpare.Modules.Reporting.Infrastructure.Persistence;

namespace SmartSpare.Modules.Reporting.Infrastructure.Jobs;

/// <summary>
/// The job <c>reporting.audit-purge</c> (#316; BA 2.8 and US18: audit records are kept 180 days and then purged
/// automatically). It calls <c>audit.purge_expired</c>, which drops the audit partitions older than 180 days as their
/// owner and refuses a shorter retention, so the job can never shorten the trail. The cut-off is the database's clock,
/// like the partitions it compares. Daily from Quartz in the single host; <c>--job reporting.audit-purge</c> of the
/// Reporting image in production (#85). Acts as the system user (ADR 0024).
/// </summary>
internal sealed partial class AuditPurgeJob(ReportingDbContext db, ILogger<AuditPurgeJob> logger) : IJob
{
    public const string JobName = "reporting.audit-purge";

    private const string PartitionCount = "SELECT count(*)::int AS \"Value\" FROM pg_inherits WHERE inhparent = 'audit.audit_log'::regclass";

    public string Name => JobName;

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        var before = await db.Database.SqlQueryRaw<int>(PartitionCount).SingleAsync(cancellationToken).ConfigureAwait(false);
        await db.Database.ExecuteSqlRawAsync("CALL audit.purge_expired()", cancellationToken).ConfigureAwait(false);
        var after = await db.Database.SqlQueryRaw<int>(PartitionCount).SingleAsync(cancellationToken).ConfigureAwait(false);
        LogPurged(before - after, after);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Audit purge: dropped {Dropped} partition(s) older than 180 days; {Left} remain.")]
    private partial void LogPurged(int dropped, int left);
}
