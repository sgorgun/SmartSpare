using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>The log of demo refreshes, the one table the refresh keeps (STAGE_7_PLAN 14.18, ADR 0032): <c>platform/0014</c>. SQL only; the model is unchanged.</summary>
    internal partial class DemoRefreshLog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(DemoRefreshLog).Assembly, "platform/0014_demo_refresh_log.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
