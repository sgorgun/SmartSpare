using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Transfer approve and cancel check the brand scope in the database too (#53). SQL only; the model is unchanged.
    /// </summary>
    internal partial class TransferBrandScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.SqlResource(typeof(TransferBrandScope).Assembly, "inventory/0034_transfer_brand_scope.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
