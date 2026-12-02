using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Trained models in the database (PR 8f1a, ADR 0034 amendment 4): <c>forecast.ml_model_artifact</c> and the pinned flag on
    /// <c>ml_model_version</c>; grants in <c>forecasting/0009</c>.
    /// </summary>
    internal partial class ModelArtifacts : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "is_pinned",
                schema: "forecast",
                table: "ml_model_version",
                type: "boolean",
                nullable: false,
                defaultValue: false,
                comment: "Pinned: the artefact is never deleted by the retention rule (ADR 0034 amendment 4); set with Forecasting.Model.Manage.")
                .Annotation("Relational:ColumnOrder", 20);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "pinned_at",
                schema: "forecast",
                table: "ml_model_version",
                type: "timestamp with time zone",
                nullable: true,
                comment: "When the model was pinned.")
                .Annotation("Relational:ColumnOrder", 22);

            migrationBuilder.AddColumn<Guid>(
                name: "pinned_by",
                schema: "forecast",
                table: "ml_model_version",
                type: "uuid",
                nullable: true,
                comment: "Who pinned the model; no cross-module FK.")
                .Annotation("Relational:ColumnOrder", 21);

            migrationBuilder.CreateTable(
                name: "ml_model_artifact",
                schema: "forecast",
                columns: table => new
                {
                    model_version_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to forecast.ml_model_version."),
                    content = table.Column<byte[]>(type: "bytea", nullable: false, comment: "The ML.NET model zip."),
                    sha256 = table.Column<string>(type: "character(64)", nullable: false, comment: "SHA-256 over the zip's entry names and contents in name order (not the container, whose timestamps change)."),
                    size_bytes = table.Column<int>(type: "integer", nullable: false, comment: "Size of the zip in bytes."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time the model was stored.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_ml_model_artifact", x => x.model_version_id);
                    table.CheckConstraint("ck_ml_model_artifact_sha", "(sha256 ~ '^[0-9a-f]{64}$'::text)");
                    table.CheckConstraint("ck_ml_model_artifact_size", "((size_bytes > 0) AND (size_bytes = octet_length(content)))");
                    table.ForeignKey(
                        name: "fk_ml_model_artifact_version",
                        column: x => x.model_version_id,
                        principalSchema: "forecast",
                        principalTable: "ml_model_version",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                },
                comment: "Trained ML.NET models (ADR 0034 amendment 4): the zip of a model version with its hash over the zip's entries; written by the training job in the version's transaction, loaded only if the hash matches.");

            migrationBuilder.SqlResource(typeof(ModelArtifacts).Assembly, "forecasting/0009_model_artifacts.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ml_model_artifact",
                schema: "forecast");

            migrationBuilder.DropColumn(
                name: "is_pinned",
                schema: "forecast",
                table: "ml_model_version");

            migrationBuilder.DropColumn(
                name: "pinned_at",
                schema: "forecast",
                table: "ml_model_version");

            migrationBuilder.DropColumn(
                name: "pinned_by",
                schema: "forecast",
                table: "ml_model_version");
        }
    }
}
