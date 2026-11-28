using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>
    /// The database check of catalogue write permissions (#232): <c>util.trg_require_write_permission</c> and <c>util.require_any_permission</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class PlatformWritePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(PlatformWritePermission).Assembly, "platform/0010_require_write_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
