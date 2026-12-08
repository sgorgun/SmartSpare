using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The audit ledger (PR 9d, STAGE_9_PLAN 3, #307, #15's first half): <c>mart.v_audit_log_masked</c> with
    /// <c>audit.v_audit_log_masked</c> kept as its deprecated alias (decision P5), and <c>mart.audit_ledger(...)</c>, the
    /// database twin of <c>GET /api/v1/reporting/audit</c> (<c>reporting/0013</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class AuditLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(AuditLedger).Assembly, "reporting/0013_audit_ledger.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
