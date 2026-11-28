using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The warehouse catalogue's permissions (PR 7j2, ADR 0028): Inventory.Warehouse.Create, .Edit and .Archive for the
    /// Administrator, the Inventory planner and the Superadministrator. SQL only; the model is unchanged.
    /// </summary>
    internal partial class WarehousePermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(WarehousePermissions).Assembly, "identity/0022_warehouse_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
        }
    }
}
