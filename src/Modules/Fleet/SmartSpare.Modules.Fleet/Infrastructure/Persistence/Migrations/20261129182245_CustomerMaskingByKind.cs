using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Customer masking by kind (STAGE_7_PLAN 14.7): a company's name as it is, a private farmer's as code and initials in <c>fleet.v_customer</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class CustomerMaskingByKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(CustomerMaskingByKind).Assembly, "fleet/0019_customer_masking_by_kind.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
