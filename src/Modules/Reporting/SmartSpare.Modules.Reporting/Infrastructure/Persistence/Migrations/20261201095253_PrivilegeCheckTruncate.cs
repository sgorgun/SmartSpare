using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>No application role may TRUNCATE: finding (h) of the privilege self-check (STAGE_7_PLAN 14.18, ADR 0032): <c>reporting/0010</c>. SQL only; the model is unchanged.</summary>
    internal partial class PrivilegeCheckTruncate : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PrivilegeCheckTruncate).Assembly, "reporting/0010_privilege_check_truncate.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
