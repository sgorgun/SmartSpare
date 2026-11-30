using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Procurement's brand copy and the brand scope of purchase-order approve and cancel in the database (#53); the grants,
    /// the write function and the redefined functions: <c>procurement/0016</c>.
    /// </summary>
    internal partial class BrandCopyAndScope : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "brand_snapshot",
                schema: "procurement",
                columns: table => new
                {
                    brand_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory brand id (catalog.brand.id); no cross-module FK."),
                    code = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Brand code, e.g. JD; the part copy names brands by it."),
                    name = table.Column<string>(type: "character varying(120)", nullable: false, comment: "Brand name."),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE = archived in Inventory."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_brand_snapshot", x => x.brand_id);
                },
                comment: "Read-only copy of the Inventory brands, fed by BrandCatalogChanged. Written only by procurement.apply_brands.");

            migrationBuilder.CreateIndex(
                name: "ix_brand_snapshot_code",
                schema: "procurement",
                table: "brand_snapshot",
                column: "code");
            migrationBuilder.SqlResource(typeof(BrandCopyAndScope).Assembly, "procurement/0016_brand_copy_and_scope.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "brand_snapshot",
                schema: "procurement");
        }
    }
}
