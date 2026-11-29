using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Machine models on the shared catalogue mechanism (PR 7l2a, STAGE_7_PLAN 3.5): code and the archive columns; then
    /// <c>fleet/0017</c> backfills the codes and adds the default-code, audit, permission, archived-brand and archive
    /// triggers; then the indexes and CHECKs.
    /// </summary>
    internal partial class MachineModelsAsCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropUniqueConstraint(
                name: "uq_machine_model_brand_name",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.AlterTable(
                name: "machine_model",
                schema: "fleet",
                comment: "Machine model, e.g. CLAAS Lexion 8900 (code CL-LEX-8900); a catalogue of the shared master-data mechanism.",
                oldComment: "Machine model, e.g. Claas Lexion 8700, John Deere 6R 150.");

            migrationBuilder.AlterColumn<string>(
                name: "model_name",
                schema: "fleet",
                table: "machine_model",
                type: "character varying(80)",
                nullable: false,
                comment: "Model name, e.g. Lexion 8900; unique per brand.",
                oldClrType: typeof(string),
                oldType: "character varying(80)");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "fleet",
                table: "machine_model",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "fleet",
                table: "machine_model",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddColumn<string>(
                name: "code",
                schema: "fleet",
                table: "machine_model",
                type: "character varying(20)",
                nullable: false,
                defaultValue: "",
                comment: "Business key, e.g. CL-LEX-8900; fixed after creation except for an administrator.")
                .Annotation("Relational:ColumnOrder", 4);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "fleet",
                table: "machine_model",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "fleet",
                table: "machine_model",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: kept on machines, cannot be chosen (SS500).")
                .Annotation("Relational:ColumnOrder", 5);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "fleet",
                table: "machine_model",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time of the last change (maintained by trigger).")
                .Annotation("Relational:ColumnOrder", 9);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "fleet",
                table: "machine_model",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            // Backfills the codes, then the default-code, audit, permission, brand and archive triggers.
            migrationBuilder.SqlResource(typeof(MachineModelsAsCatalogue).Assembly, "fleet/0017_machine_models_as_catalogue.sql");

            migrationBuilder.CreateIndex(
                name: "ix_machine_model_code_trgm",
                schema: "fleet",
                table: "machine_model",
                column: "code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_machine_model_name_trgm",
                schema: "fleet",
                table: "machine_model",
                column: "model_name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "uq_machine_model_brand_name",
                schema: "fleet",
                table: "machine_model",
                columns: new[] { "brand_id", "model_name" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_machine_model_code",
                schema: "fleet",
                table: "machine_model",
                column: "code",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_model_archived",
                schema: "fleet",
                table: "machine_model",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_model_code",
                schema: "fleet",
                table: "machine_model",
                sql: "((code)::text ~ '^[A-Z0-9-]{2,20}$'::text)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_machine_model_code_trgm",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropIndex(
                name: "ix_machine_model_name_trgm",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropIndex(
                name: "uq_machine_model_brand_name",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropIndex(
                name: "uq_machine_model_code",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_model_archived",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_model_code",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "code",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "fleet",
                table: "machine_model");

            migrationBuilder.AlterTable(
                name: "machine_model",
                schema: "fleet",
                comment: "Machine model, e.g. Claas Lexion 8700, John Deere 6R 150.",
                oldComment: "Machine model, e.g. CLAAS Lexion 8900 (code CL-LEX-8900); a catalogue of the shared master-data mechanism.");

            migrationBuilder.AlterColumn<string>(
                name: "model_name",
                schema: "fleet",
                table: "machine_model",
                type: "character varying(80)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(80)",
                oldComment: "Model name, e.g. Lexion 8900; unique per brand.");

            migrationBuilder.AddUniqueConstraint(
                name: "uq_machine_model_brand_name",
                schema: "fleet",
                table: "machine_model",
                columns: new[] { "brand_id", "model_name" });
        }
    }
}
