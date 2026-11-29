using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>
    /// One masking rule for the whole system (STAGE_7_PLAN 14.7): <c>util.mask_name</c> gives initials ("J. P."), and
    /// <c>util.mask_email</c> and <c>util.mask_phone</c> hide fully. SQL only; the model is unchanged.
    /// </summary>
    internal partial class OneMaskingRule : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(OneMaskingRule).Assembly, "platform/0011_one_masking_rule.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
