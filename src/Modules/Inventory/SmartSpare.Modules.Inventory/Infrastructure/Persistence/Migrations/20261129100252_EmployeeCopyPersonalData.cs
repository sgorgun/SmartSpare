using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The employee copy's display name hidden from <c>app_read</c> (security fix, STAGE_7_PLAN 12.1). SQL only; the model is unchanged.
    /// </summary>
    internal partial class EmployeeCopyPersonalData : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(EmployeeCopyPersonalData).Assembly, "inventory/0030_employee_copy_personal_data.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
