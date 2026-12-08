using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The database twin of the account rules (STAGE_9_PLAN 8 R7, #520): <c>identity/0036</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class AppUserWriteRule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(AppUserWriteRule).Assembly, "identity/0036_app_user_write_rule.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
