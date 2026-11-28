using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Transport routes as maintained data (PR 7j2b): the archive columns, then <c>inventory/0028</c> with the audit, the grants
    /// without UPDATE on the pair, the route guard and the archived-route check on new transfers.
    /// </summary>
    internal partial class WarehouseRoutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "inventory",
                table: "warehouse_route",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "inventory",
                table: "warehouse_route",
                type: "uuid",
                nullable: true,
                comment: "User who archived the route (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "inventory",
                table: "warehouse_route",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: kept on transfers and history, no new transfers (SS500).")
                .Annotation("Relational:ColumnOrder", 5);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "inventory",
                table: "warehouse_route",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "inventory",
                table: "warehouse_route",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.AddCheckConstraint(
                name: "ck_warehouse_route_archived",
                schema: "inventory",
                table: "warehouse_route",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.SqlResource(typeof(WarehouseRoutes).Assembly, "inventory/0028_warehouse_routes.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_warehouse_route_archived",
                schema: "inventory",
                table: "warehouse_route");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "inventory",
                table: "warehouse_route");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "inventory",
                table: "warehouse_route");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "inventory",
                table: "warehouse_route");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "inventory",
                table: "warehouse_route");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "inventory",
                table: "warehouse_route");
        }
    }
}
