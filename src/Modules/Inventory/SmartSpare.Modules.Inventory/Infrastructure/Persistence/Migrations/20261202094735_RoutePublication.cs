using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The warehouses whose routes changed (PR 8c2b, ADR 0034): marked by a trigger on <c>inventory.warehouse_route</c> and
    /// published with their routes by <c>inventory.demand-publish</c> (<c>inventory/0041</c>).
    /// </summary>
    internal partial class RoutePublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "route_publication",
                schema: "inventory",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Origin warehouse of the changed routes."),
                    dirty_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Since when the routes have changes not yet published; NULL = published."),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Time of the last publication.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_route_publication", x => x.warehouse_id);
                },
                comment: "Warehouses whose routes changed (ADR 0034): dirty since a route of the warehouse was written; published with the warehouse as WarehouseCatalogChanged by inventory.demand-publish.");

            migrationBuilder.SqlResource(typeof(RoutePublication).Assembly, "inventory/0041_route_publication.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "route_publication",
                schema: "inventory");
        }
    }
}
