using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>
    /// The audit purge as a job (#316): <c>platform/0015</c> makes <c>audit.purge_expired</c> run as its owner with a
    /// retention of at least 180 days, callable by the job <c>reporting.audit-purge</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class AuditPurgeJob : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(AuditPurgeJob).Assembly, "platform/0015_audit_purge_job.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
