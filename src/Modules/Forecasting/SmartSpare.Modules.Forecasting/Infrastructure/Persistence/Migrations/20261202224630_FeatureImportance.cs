using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Feature importance and the reproducibility record (PR 8f2b2, STAGE_8_PLAN 15.3 and 15.7): <c>forecast.feature_importance</c>
    /// and the commit, data hash and seed on <c>ml_model_version</c>, with their grants (<c>forecasting/0014</c>).
    /// </summary>
    internal partial class FeatureImportance : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "data_sha256",
                schema: "forecast",
                table: "ml_model_version",
                type: "character(64)",
                nullable: true,
                comment: "SHA-256 of the training snapshot: the ordered series, the window and the demand-key revision (15.7).")
                .Annotation("Relational:ColumnOrder", 24);

            migrationBuilder.AddColumn<string>(
                name: "git_commit",
                schema: "forecast",
                table: "ml_model_version",
                type: "character varying(40)",
                nullable: true,
                comment: "Commit the training code was built from (STAGE_8_PLAN 15.7); NULL when the build had no git history.")
                .Annotation("Relational:ColumnOrder", 23);

            migrationBuilder.AddColumn<int>(
                name: "seed",
                schema: "forecast",
                table: "ml_model_version",
                type: "integer",
                nullable: true,
                comment: "Seed of the training (15.7); the same commit, data and seed give the same model hash.")
                .Annotation("Relational:ColumnOrder", 25);

            migrationBuilder.CreateTable(
                name: "feature_importance",
                schema: "forecast",
                columns: table => new
                {
                    model_version_id = table.Column<int>(type: "integer", nullable: false, comment: "Model version."),
                    feature = table.Column<string>(type: "character varying(40)", nullable: false, comment: "Feature as the model reads it (a categorical feature is shuffled as a whole)."),
                    rank = table.Column<int>(type: "integer", nullable: false, comment: "1 for the most important feature."),
                    rmse_increase = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "Mean rise of the validation RMSE in units over the seeded permutations."),
                    rmse_increase_std = table.Column<decimal>(type: "numeric(12,4)", nullable: false, comment: "Standard deviation of the rise over the permutations.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_feature_importance", x => new { x.model_version_id, x.feature });
                    table.ForeignKey(
                        name: "fk_feature_importance_model",
                        column: x => x.model_version_id,
                        principalSchema: "forecast",
                        principalTable: "ml_model_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Permutation feature importance of a model version on the validation rows of its demand class: RMSE rise when a feature is shuffled (STAGE_8_PLAN 15.3).");
        
            migrationBuilder.SqlResource(typeof(FeatureImportance).Assembly, "forecasting/0014_feature_importance.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "feature_importance",
                schema: "forecast");

            migrationBuilder.DropColumn(
                name: "data_sha256",
                schema: "forecast",
                table: "ml_model_version");

            migrationBuilder.DropColumn(
                name: "git_commit",
                schema: "forecast",
                table: "ml_model_version");

            migrationBuilder.DropColumn(
                name: "seed",
                schema: "forecast",
                table: "ml_model_version");
        }
    }
}
