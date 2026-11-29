using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The employee copy's display name and the supplier contacts' personal data hidden from <c>app_read</c>, with a masked contact view (security fix, STAGE_7_PLAN 12.1). SQL only; the model is unchanged.
    /// </summary>
    internal partial class PersonalDataHiddenFromAppRead : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PersonalDataHiddenFromAppRead).Assembly, "procurement/0012_personal_data_hidden_from_app_read.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
