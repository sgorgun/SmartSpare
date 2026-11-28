using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The supplier catalogue's permissions (PR 7k2, ADR 0030 decision 6): Procurement.Supplier.View for every role,
    /// .Create and .Archive for the Administrator and the Superadministrator. SQL only; the model is unchanged.
    /// </summary>
    internal partial class SupplierPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(SupplierPermissions).Assembly, "identity/0023_supplier_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
