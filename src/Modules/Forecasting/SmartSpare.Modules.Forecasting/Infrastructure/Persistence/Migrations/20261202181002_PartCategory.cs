using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The features of 8f2a (STAGE_8_PLAN 15.15): the part copy gains the category (<c>forecasting/0012</c>, forecast.apply_parts
    /// with the categories), and the forecast method enum gains the TSB + model combination.
    /// </summary>
    internal partial class PartCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed");

            migrationBuilder.AddColumn<string>(
                name: "category_code",
                schema: "forecast",
                table: "part_snapshot",
                type: "character varying(30)",
                nullable: true,
                comment: "Part category code (a feature of the model, PR 8f2a); NULL until an event that carries it arrives.")
                .Annotation("Relational:ColumnOrder", 9);

            migrationBuilder.SqlResource(typeof(PartCategory).Assembly, "forecasting/0012_part_category.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "category_code",
                schema: "forecast",
                table: "part_snapshot");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed");
        }
    }
}
