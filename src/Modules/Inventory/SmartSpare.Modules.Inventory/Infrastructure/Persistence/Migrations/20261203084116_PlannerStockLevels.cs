using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Stock levels "set by planner" (PR 8g1a1, STAGE_8_PLAN 14.2, #335): who saved the levels of a part in a hub and when, and
    /// the database twin of Inventory.Stock.EditLevels with the stamp of the mark (<c>inventory/0043</c>).
    /// </summary>
    internal partial class PlannerStockLevels : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "levels_set_by",
                schema: "inventory",
                table: "warehouse_part",
                type: "uuid",
                nullable: true,
                comment: "Account (iam.app_user) that saved the levels: marked \"set by planner\", so the planner's safety stock wins over the computed one (STAGE_8_PLAN 14.2); NULL after \"Revert to computed\". Stamped by trg_warehouse_part_levels.")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "levels_set_at",
                schema: "inventory",
                table: "warehouse_part",
                type: "timestamp with time zone",
                nullable: true,
                comment: "When the levels were set by the planner (stamped by trg_warehouse_part_levels).")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddCheckConstraint(
                name: "ck_warehouse_part_levels_set",
                schema: "inventory",
                table: "warehouse_part",
                sql: "((levels_set_by IS NULL) = (levels_set_at IS NULL))");

            migrationBuilder.SqlResource(typeof(PlannerStockLevels).Assembly, "inventory/0043_planner_stock_levels.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_warehouse_part_levels_set",
                schema: "inventory",
                table: "warehouse_part");

            migrationBuilder.DropColumn(
                name: "levels_set_at",
                schema: "inventory",
                table: "warehouse_part");

            migrationBuilder.DropColumn(
                name: "levels_set_by",
                schema: "inventory",
                table: "warehouse_part");
        }
    }
}
