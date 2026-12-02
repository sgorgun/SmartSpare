using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Unflagging exceptional demand with the user's reason (PR 8d, #104, US08; <c>inventory/0042</c>). SQL only; the model is unchanged.
    /// </summary>
    internal partial class UnflagExceptionalDemand : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(UnflagExceptionalDemand).Assembly, "inventory/0042_unflag_exceptional_demand.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
