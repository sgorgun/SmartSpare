using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The customer catalogue's permissions, the two personal-data ones included (PR 7l1b, STAGE_7_PLAN 14.5), granted through
    /// <c>iam.grant_default_permission</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class CustomerPermissions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(CustomerPermissions).Assembly, "identity/0025_customer_permissions.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
