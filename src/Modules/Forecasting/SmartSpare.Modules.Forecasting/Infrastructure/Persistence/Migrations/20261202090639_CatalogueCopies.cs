using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forecasting's copies of the catalogue (PR 8c2a, ADR 0034 decision 1, MODULE_MAPPING X17 and X21): the demand keys
    /// (<c>forecast.demand_key_copy</c>, from <c>PartDemandKeysChanged</c>, newer revision wins) and the parts with their
    /// brand id (<c>forecast.part_snapshot</c>, from <c>PartCatalogChanged</c>); apply functions and grants in <c>forecasting/0007</c>.
    /// </summary>
    internal partial class CatalogueCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demand_key_copy",
                schema: "forecast",
                columns: table => new
                {
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id; no cross-module FK."),
                    current_part_id = table.Column<long>(type: "bigint", nullable: false, comment: "End of the part's supersession chain."),
                    group_id = table.Column<long>(type: "bigint", nullable: false, comment: "Interchangeability group of the current part (its smallest part id): the series the demand belongs to."),
                    factor = table.Column<decimal>(type: "numeric", nullable: false, comment: "Units of the current part per unit of the part's demand (product of the chain's scaling factors).")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_key_copy", x => x.part_id);
                    table.CheckConstraint("ck_demand_key_copy_factor", "(factor > (0)::numeric)");
                },
                comment: "Read-only copy of the non-trivial rows of Inventory's catalog.v_part_demand_key (ADR 0027 decision 5, ADR 0034), fed by PartDemandKeysChanged; a part without a row maps to itself. Written only by forecast.apply_demand_keys.");

            migrationBuilder.CreateTable(
                name: "demand_key_revision",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Always 1."),
                    revision = table.Column<long>(type: "bigint", nullable: false, comment: "Revision of the applied set."),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the revision was applied.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_key_revision", x => x.id);
                    table.CheckConstraint("ck_demand_key_revision_single", "(id = 1)");
                },
                comment: "Newest PartDemandKeysChanged revision applied (one row); an older or repeated event is ignored. Written only by forecast.apply_demand_keys.");

            migrationBuilder.CreateTable(
                name: "part_snapshot",
                schema: "forecast",
                columns: table => new
                {
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id; no cross-module FK."),
                    brand_id = table.Column<short>(type: "smallint", nullable: true, comment: "Inventory brand id; NULL until an event that carries it arrives."),
                    brand_code = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Brand code."),
                    oem_part_number = table.Column<string>(type: "character varying(40)", nullable: false, comment: "OEM part number."),
                    description = table.Column<string>(type: "character varying(300)", nullable: false, comment: "Part description."),
                    unit_of_measure = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Unit of measure code."),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "False for an archived part."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event the row came from; an older event is ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the row was last applied.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_part_snapshot", x => x.part_id);
                },
                comment: "Read-only copy of Inventory's catalogue parts (MODULE_MAPPING X17, ADR 0034), fed by PartCatalogChanged, newest event per part wins; the brand id scopes decisions. Written only by forecast.apply_parts.");

            migrationBuilder.CreateIndex(
                name: "ix_demand_key_copy_group",
                schema: "forecast",
                table: "demand_key_copy",
                column: "group_id");

            migrationBuilder.CreateIndex(
                name: "ix_part_snapshot_brand",
                schema: "forecast",
                table: "part_snapshot",
                column: "brand_id");

            migrationBuilder.SqlResource(typeof(CatalogueCopies).Assembly, "forecasting/0007_catalogue_copies.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demand_key_copy",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "demand_key_revision",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "part_snapshot",
                schema: "forecast");
        }
    }
}
