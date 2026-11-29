using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The permission to see supplier contacts unmasked (PR 7l1c), granted through <c>iam.grant_default_permission</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class SupplierContactPermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(SupplierContactPermission).Assembly, "identity/0028_supplier_contact_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
