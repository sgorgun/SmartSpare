using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Writing a supplier contact needs <c>Procurement.Supplier.ViewPersonalData</c> in the database too (STAGE_7_PLAN 14.7). SQL only; the model is unchanged.
    /// </summary>
    internal partial class ContactPersonalDataPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(ContactPersonalDataPermission).Assembly, "procurement/0013_contact_personal_data_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
