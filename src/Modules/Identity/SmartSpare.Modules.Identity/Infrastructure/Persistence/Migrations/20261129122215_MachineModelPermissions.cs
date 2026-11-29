using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The machine model catalogue's permissions (PR 7l2a), granted through <c>iam.grant_default_permission</c>. SQL only; the
    /// model is unchanged.
    /// </summary>
    internal partial class MachineModelPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(MachineModelPermissions).Assembly, "identity/0026_machine_model_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
