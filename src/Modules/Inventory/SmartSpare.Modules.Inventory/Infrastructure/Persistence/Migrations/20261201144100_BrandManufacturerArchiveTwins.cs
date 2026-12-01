using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Database twins of the brand and manufacturer archive guards (#315): <c>inventory/0038</c> with
    /// <c>catalog.brand_archive_reasons</c>, <c>catalog.manufacturer_archive_reasons</c> and the triggers that call them (SS501).
    /// </summary>
    internal partial class BrandManufacturerArchiveTwins : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            migrationBuilder.SqlResource(typeof(BrandManufacturerArchiveTwins).Assembly, "inventory/0038_brand_manufacturer_archive_twins.sql");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql("""
                DROP TRIGGER trg_manufacturer_catalogue_guard ON catalog.manufacturer;
                DROP TRIGGER trg_brand_catalogue_guard ON catalog.brand;
                DROP FUNCTION catalog.trg_manufacturer_catalogue_guard();
                DROP FUNCTION catalog.trg_brand_catalogue_guard();
                DROP FUNCTION catalog.manufacturer_archive_reasons(smallint);
                DROP FUNCTION catalog.brand_archive_reasons(smallint);
                """);
    }
}
