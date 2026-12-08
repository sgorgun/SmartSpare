using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Identity.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The counter sale permission Inventory.Sale.Record for keepers and administrators (PR 9e, STAGE_9_PLAN 4, #479): <c>identity/0035_counter_sale_permission.sql</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class CounterSalePermission : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(CounterSalePermission).Assembly, "identity/0035_counter_sale_permission.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
