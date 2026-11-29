using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Customers on the shared catalogue mechanism (PR 7l1b, STAGE_7_PLAN 3.5 and 14.5): name, kind, anonymisation and the
    /// archive columns; then <c>fleet/0016</c> backfills names and archive state from <c>is_active</c> and adds the
    /// personal-data grants, the masked view, the audit, permission, anonymised and archive triggers and
    /// <c>fleet.anonymise_customer</c>; then the CHECKs, and <c>is_active</c> goes.
    /// </summary>
    internal partial class CustomersAsCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "customer",
                schema: "fleet",
                comment: "Machine owner: a farm company or a private farmer. The name is personal data (masked without Fleet.Customer.ViewPersonalData, never audited or published, erased by fleet.anonymise_customer); the ERP id is stored only as an HMAC.",
                oldComment: "Machine owner (farm). Pseudonymised: only a code and an HMAC of the ERP id are stored, no names or contacts.");

            migrationBuilder.AlterColumn<byte[]>(
                name: "erp_ref_hash",
                schema: "fleet",
                table: "customer",
                type: "bytea",
                nullable: true,
                comment: "HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id. Erased by anonymisation.",
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true,
                oldComment: "HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id.");

            migrationBuilder.AlterColumn<string>(
                name: "customer_code",
                schema: "fleet",
                table: "customer",
                type: "character varying(12)",
                nullable: false,
                comment: "Pseudonymous business key, e.g. CUST-000007; never changes after creation.",
                oldClrType: typeof(string),
                oldType: "character varying(12)");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "anonymised_at",
                schema: "fleet",
                table: "customer",
                type: "timestamp with time zone",
                nullable: true,
                comment: "When fleet.anonymise_customer erased the personal data; an anonymised customer is never changed again (SS503).")
                .Annotation("Relational:ColumnOrder", 9);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "fleet",
                table: "customer",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 11);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "fleet",
                table: "customer",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 12);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "fleet",
                table: "customer",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: kept on history, cannot be chosen (SS500).")
                .Annotation("Relational:ColumnOrder", 10);

            migrationBuilder.AddColumn<string>(
                name: "kind",
                schema: "fleet",
                table: "customer",
                type: "character varying(10)",
                nullable: false,
                defaultValueSql: "'company'::character varying",
                comment: "company or individual (a private farmer).")
                .Annotation("Relational:ColumnOrder", 8);

            migrationBuilder.AddColumn<string>(
                name: "name",
                schema: "fleet",
                table: "customer",
                type: "character varying(200)",
                nullable: false,
                defaultValue: "",
                comment: "Name of the farm or the farmer: personal data. Masked without Fleet.Customer.ViewPersonalData, left out of the audit trail; 'Anonymised Customer' after anonymisation.")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "fleet",
                table: "customer",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time of the last change (maintained by trigger).")
                .Annotation("Relational:ColumnOrder", 13);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "fleet",
                table: "customer",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "ix_customer_code_trgm",
                schema: "fleet",
                table: "customer",
                column: "customer_code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_customer_name_trgm",
                schema: "fleet",
                table: "customer",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            // Backfills names and archive columns from is_active, then the triggers, grants, masked view and functions.
            migrationBuilder.SqlResource(typeof(CustomersAsCatalogue).Assembly, "fleet/0016_customers_as_catalogue.sql");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_archived",
                schema: "fleet",
                table: "customer",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_kind",
                schema: "fleet",
                table: "customer",
                sql: "((kind)::text = ANY (ARRAY['company'::text, 'individual'::text]))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_customer_name",
                schema: "fleet",
                table: "customer",
                sql: "(length(btrim((name)::text)) >= 1)");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "fleet",
                table: "customer");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_customer_code_trgm",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropIndex(
                name: "ix_customer_name_trgm",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_archived",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_kind",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropCheckConstraint(
                name: "ck_customer_name",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "anonymised_at",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "kind",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "name",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "updated_at",
                schema: "fleet",
                table: "customer");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "fleet",
                table: "customer");

            migrationBuilder.AlterTable(
                name: "customer",
                schema: "fleet",
                comment: "Machine owner (farm). Pseudonymised: only a code and an HMAC of the ERP id are stored, no names or contacts.",
                oldComment: "Machine owner: a farm company or a private farmer. The name is personal data (masked without Fleet.Customer.ViewPersonalData, never audited or published, erased by fleet.anonymise_customer); the ERP id is stored only as an HMAC.");

            migrationBuilder.AlterColumn<byte[]>(
                name: "erp_ref_hash",
                schema: "fleet",
                table: "customer",
                type: "bytea",
                nullable: true,
                comment: "HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id.",
                oldClrType: typeof(byte[]),
                oldType: "bytea",
                oldNullable: true,
                oldComment: "HMAC-SHA256 of the ERP customer id (util.pseudonymise); allows matching re-imports without storing the id. Erased by anonymisation.");

            migrationBuilder.AlterColumn<string>(
                name: "customer_code",
                schema: "fleet",
                table: "customer",
                type: "character varying(12)",
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(12)",
                oldComment: "Pseudonymous business key, e.g. CUST-000007; never changes after creation.");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "fleet",
                table: "customer",
                type: "boolean",
                nullable: false,
                defaultValueSql: "true",
                comment: "FALSE = deactivated, kept for history.")
                .Annotation("Relational:ColumnOrder", 5);
        }
    }
}
