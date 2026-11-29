using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The privilege self-check covers every module's personal-data columns and accepts column grants that leave them out (security fix, STAGE_7_PLAN 12.1). SQL only; the model is unchanged.
    /// </summary>
    internal partial class PrivilegeCheckPersonalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PrivilegeCheckPersonalData).Assembly, "reporting/0009_privilege_check_personal_data.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
