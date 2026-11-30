using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>
    /// Brand scope in the database too (#53): <c>app.brand_ids</c> and <c>util.require_brand_scope</c>. SQL only; the model is unchanged.
    /// </summary>
    internal partial class BrandScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {

            migrationBuilder.SqlResource(typeof(BrandScope).Assembly, "platform/0013_brand_scope.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {

        }
    }
}
