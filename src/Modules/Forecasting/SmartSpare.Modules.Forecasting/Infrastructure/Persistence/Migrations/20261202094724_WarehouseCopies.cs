using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forecasting's warehouse and route copies and the primary supplier's order terms (PR 8c2b, ADR 0034 decision 1,
    /// MODULE_MAPPING X17): <c>forecast.warehouse_copy</c> and <c>forecast.route_copy</c> from <c>WarehouseCatalogChanged</c>,
    /// MOQ, pack size and price in effect on <c>forecast.primary_supplier_copy</c>; functions and grants in <c>forecasting/0008</c>.
    /// </summary>
    internal partial class WarehouseCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "currency_code",
                schema: "forecast",
                table: "primary_supplier_copy",
                type: "character(3)",
                nullable: true,
                comment: "Currency of unit_price (ISO 4217).")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddColumn<decimal>(
                name: "moq",
                schema: "forecast",
                table: "primary_supplier_copy",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Minimum order quantity of the primary supplier (PR 8c2b); NULL = none or not yet stated.")
                .Annotation("Relational:ColumnOrder", 5);

            migrationBuilder.AddColumn<decimal>(
                name: "pack_size",
                schema: "forecast",
                table: "primary_supplier_copy",
                type: "numeric(12,3)",
                nullable: true,
                comment: "Pack size of the primary supplier (PR 8c2b); NULL = none or not yet stated.")
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_price",
                schema: "forecast",
                table: "primary_supplier_copy",
                type: "numeric(12,2)",
                nullable: true,
                comment: "Price of the primary supplier in effect when the event was written, an estimate for the recommendation (PR 8c2b, ADR 0030); NULL = no price in effect.")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.CreateTable(
                name: "route_copy",
                schema: "forecast",
                columns: table => new
                {
                    from_warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Origin warehouse."),
                    to_warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Destination warehouse."),
                    distance_km = table.Column<decimal>(type: "numeric(6,1)", nullable: false, comment: "Road distance in km."),
                    transit_hours = table.Column<decimal>(type: "numeric(5,1)", nullable: false, comment: "Transit time in hours."),
                    transport_cost_eur = table.Column<decimal>(type: "numeric(10,2)", nullable: false, comment: "Transport cost per shipment in EUR.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_copy", x => new { x.from_warehouse_id, x.to_warehouse_id });
                },
                comment: "Read-only copy of Inventory's active routes (ADR 0034), replaced per origin warehouse by an event that states them. Written only by forecast.apply_warehouses.");

            migrationBuilder.CreateTable(
                name: "warehouse_copy",
                schema: "forecast",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory warehouse id; no cross-module FK."),
                    code = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Warehouse code."),
                    name = table.Column<string>(type: "character varying(120)", nullable: false, comment: "Warehouse name."),
                    is_central_hub = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE for the central hub."),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE = archived; not planned."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the warehouse fields; older events are ignored."),
                    routes_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "OccurredAt of the event that wrote the routes; NULL = none stated yet."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouse_copy", x => x.warehouse_id);
                },
                comment: "Read-only copy of Inventory's warehouses (ADR 0034, X17), fed by WarehouseCatalogChanged, newest event per warehouse wins; routes_occurred_at gates the routes, which only some events state. Written only by forecast.apply_warehouses.");

            migrationBuilder.SqlResource(typeof(WarehouseCopies).Assembly, "forecasting/0008_warehouse_copies.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "route_copy",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "warehouse_copy",
                schema: "forecast");

            migrationBuilder.DropColumn(
                name: "currency_code",
                schema: "forecast",
                table: "primary_supplier_copy");

            migrationBuilder.DropColumn(
                name: "moq",
                schema: "forecast",
                table: "primary_supplier_copy");

            migrationBuilder.DropColumn(
                name: "pack_size",
                schema: "forecast",
                table: "primary_supplier_copy");

            migrationBuilder.DropColumn(
                name: "unit_price",
                schema: "forecast",
                table: "primary_supplier_copy");
        }
    }
}
