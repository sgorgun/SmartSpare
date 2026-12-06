using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The recommendation engine (PR 8h, STAGE_8_PLAN 5.3-5.4): the transitional cross-module objects go first
    /// (<c>forecasting/0024</c>: <c>fn_stock_position</c> and the old <c>v_recommendation_explained</c>), then
    /// <c>recommendation</c> gains the proposal's shortage, route and supplier terms and the "no supplier" flag, and
    /// <c>forecasting/0025</c> creates the local explanation view and the run's functions to expire and clear proposals.
    /// </summary>
    internal partial class Recommendations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.SqlResource(typeof(Recommendations).Assembly, "forecasting/0024_drop_transitional_recommendation_objects.sql");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recommendation_kind_purchase",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.AlterColumn<decimal>(
                name: "estimated_cost_eur",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,2)",
                nullable: true,
                comment: "Cost of the proposal: the route's transport cost, or quantity x the supplier's EUR price; NULL when the price is unknown (8h).",
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)");

            migrationBuilder.AddColumn<decimal>(
                name: "moq",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,3)",
                nullable: true,
                comment: "A purchase's minimum order quantity from the primary supplier's terms as of the run.")
                .Annotation("Relational:ColumnOrder", 27);

            migrationBuilder.AddColumn<bool>(
                name: "no_supplier",
                schema: "forecast",
                table: "recommendation",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "A purchase with no primary supplier for the part: flagged and kept (STAGE_8_PLAN 5.3).")
                .Annotation("Relational:ColumnOrder", 30);

            migrationBuilder.AddColumn<decimal>(
                name: "pack_size",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,3)",
                nullable: true,
                comment: "A purchase's pack size: the quantity is rounded up to whole packs.")
                .Annotation("Relational:ColumnOrder", 28);

            migrationBuilder.AddColumn<decimal>(
                name: "shortage_qty",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,3)",
                nullable: true,
                comment: "The hub's shortage, ceil(-net), that the proposal covers in whole or part (8h, STAGE_8_PLAN 5.3); NULL for proposals before 8h.")
                .Annotation("Relational:ColumnOrder", 25);

            migrationBuilder.AddColumn<decimal>(
                name: "transit_hours",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(6,2)",
                nullable: true,
                comment: "A transfer's route transit time as of the run (at most 24 h, US10).")
                .Annotation("Relational:ColumnOrder", 26);

            migrationBuilder.AddColumn<decimal>(
                name: "unit_price_eur",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,4)",
                nullable: true,
                comment: "The primary supplier's unit price in EUR as of the run; NULL when unknown or in another currency.")
                .Annotation("Relational:ColumnOrder", 29);

            migrationBuilder.AddCheckConstraint(
                name: "ck_recommendation_kind_purchase",
                schema: "forecast",
                table: "recommendation",
                sql: "((kind <> 'purchase'::forecast.recommendation_kind) OR (((supplier_id IS NOT NULL) <> no_supplier) AND (donor_warehouse_id IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recommendation_no_supplier",
                schema: "forecast",
                table: "recommendation",
                sql: "((NOT no_supplier) OR (kind = 'purchase'::forecast.recommendation_kind))");

            migrationBuilder.SqlResource(typeof(Recommendations).Assembly, "forecasting/0025_recommendations.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_recommendation_kind_purchase",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropCheckConstraint(
                name: "ck_recommendation_no_supplier",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "moq",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "no_supplier",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "pack_size",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "shortage_qty",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "transit_hours",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.DropColumn(
                name: "unit_price_eur",
                schema: "forecast",
                table: "recommendation");

            migrationBuilder.AlterColumn<decimal>(
                name: "estimated_cost_eur",
                schema: "forecast",
                table: "recommendation",
                type: "numeric(12,2)",
                nullable: false,
                defaultValue: 0m,
                oldClrType: typeof(decimal),
                oldType: "numeric(12,2)",
                oldNullable: true,
                oldComment: "Cost of the proposal: the route's transport cost, or quantity x the supplier's EUR price; NULL when the price is unknown (8h).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_recommendation_kind_purchase",
                schema: "forecast",
                table: "recommendation",
                sql: "((kind <> 'purchase'::forecast.recommendation_kind) OR ((supplier_id IS NOT NULL) AND (donor_warehouse_id IS NULL)))");
        }
    }
}
