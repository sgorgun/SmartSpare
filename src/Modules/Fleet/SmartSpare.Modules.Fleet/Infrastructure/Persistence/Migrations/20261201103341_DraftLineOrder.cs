using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// A drafted service order numbers its works and kit lines in a fixed order, not in the planner's (STAGE_7_PLAN 12.1,
    /// 14.18; <c>fleet/0024</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class DraftLineOrder : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(DraftLineOrder).Assembly, "fleet/0024_draft_line_order.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
