using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Warehouses on the shared catalogue mechanism (PR 7j2): the archive columns, trigram indexes and a unique index on
    /// the code; then <c>inventory/0027</c> backfills the archive columns from <c>is_active</c> and adds the triggers, the grants
    /// without UPDATE on the code, the archive guard and the view of archived hubs still in use; then <c>is_active</c> goes.
    /// </summary>
    internal partial class WarehousesAsCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropUniqueConstraint(
                name: "uq_warehouse_code",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "warehouse",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()",
                oldComment: "Time the record was created.")
                .Annotation("Relational:ColumnOrder", 53)
                .OldAnnotation("Relational:ColumnOrder", 9);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "inventory",
                table: "warehouse",
                type: "character varying(10)",
                nullable: false,
                comment: "Business key, e.g. KLP; fixed for everyone after creation (no UPDATE grant on the column).",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldComment: "Business code (natural key).");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "inventory",
                table: "warehouse",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 51);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "inventory",
                table: "warehouse",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 52);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "inventory",
                table: "warehouse",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: kept on history, cannot be chosen (SS500).")
                .Annotation("Relational:ColumnOrder", 50);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "inventory",
                table: "warehouse",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 54);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "inventory",
                table: "warehouse",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_warehouse_code_trgm",
                schema: "inventory",
                table: "warehouse",
                column: "code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_warehouse_name_trgm",
                schema: "inventory",
                table: "warehouse",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "uq_warehouse_code",
                schema: "inventory",
                table: "warehouse",
                column: "code",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_warehouse_archived",
                schema: "inventory",
                table: "warehouse",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.SqlResource(typeof(WarehousesAsCatalogue).Assembly, "inventory/0027_warehouses_as_catalogue.sql");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "inventory",
                table: "warehouse");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_warehouse_code_trgm",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropIndex(
                name: "ix_warehouse_name_trgm",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropIndex(
                name: "uq_warehouse_code",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropCheckConstraint(
                name: "ck_warehouse_archived",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "inventory",
                table: "warehouse");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "created_at",
                schema: "inventory",
                table: "warehouse",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time the record was created.",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 9)
                .OldAnnotation("Relational:ColumnOrder", 53);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "inventory",
                table: "warehouse",
                type: "character varying(10)",
                nullable: false,
                comment: "Business code (natural key).",
                oldClrType: typeof(string),
                oldType: "character varying(10)",
                oldComment: "Business key, e.g. KLP; fixed for everyone after creation (no UPDATE grant on the column).");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "inventory",
                table: "warehouse",
                type: "boolean",
                nullable: false,
                defaultValueSql: "true",
                comment: "FALSE = deactivated, kept for history.")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddUniqueConstraint(
                name: "uq_warehouse_code",
                schema: "inventory",
                table: "warehouse",
                column: "code");
        }
    }
}
