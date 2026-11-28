using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Suppliers on the shared catalogue mechanism (PR 7k2, ADR 0030): the archive columns, trigram indexes and unique
    /// indexes on code and name; the contact persons and Procurement's copies of parts and employees; then
    /// <c>procurement/0007</c> backfills the archive columns from <c>is_active</c> and adds the audit, permission and archive
    /// triggers, the contact anonymisation and the copies' write functions; then <c>is_active</c> goes.
    /// </summary>
    internal partial class SuppliersAsCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropUniqueConstraint(
                name: "uq_supplier_code",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropUniqueConstraint(
                name: "uq_supplier_name",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.AlterTable(
                name: "supplier",
                schema: "procurement",
                comment: "OEM suppliers and distributors. Company data only; their contact persons are personal data in procurement.supplier_contact.",
                oldComment: "OEM suppliers / distributors. Business contact data only (no personal data).");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "procurement",
                table: "supplier",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()",
                oldComment: "Time of the last change (maintained by trigger).")
                .Annotation("Relational:ColumnOrder", 54)
                .OldAnnotation("Relational:ColumnOrder", 9);

            migrationBuilder.AlterColumn<string>(
                name: "currency_code",
                schema: "procurement",
                table: "supplier",
                type: "character(3)",
                nullable: false,
                defaultValueSql: "'EUR'::bpchar",
                comment: "ISO 4217 default currency of the supplier's prices (ref.currency).",
                oldClrType: typeof(string),
                oldType: "character(3)",
                oldDefaultValueSql: "'EUR'::bpchar");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "created_at",
                schema: "procurement",
                table: "supplier",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()",
                oldComment: "Time the record was created.")
                .Annotation("Relational:ColumnOrder", 53)
                .OldAnnotation("Relational:ColumnOrder", 8);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "procurement",
                table: "supplier",
                type: "character varying(20)",
                nullable: false,
                comment: "Business key, e.g. CLAAS-PL; never changes after creation.",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldComment: "Business code (natural key).");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "procurement",
                table: "supplier",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 51);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "procurement",
                table: "supplier",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 52);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "procurement",
                table: "supplier",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: kept on history, cannot be chosen (SS500).")
                .Annotation("Relational:ColumnOrder", 50);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "procurement",
                table: "supplier",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateTable(
                name: "employee_snapshot",
                schema: "procurement",
                columns: table => new
                {
                    employee_id = table.Column<Guid>(type: "uuid", nullable: false, comment: "Identity employee id (iam.employee.id); no cross-module FK."),
                    code = table.Column<string>(type: "character varying(20)", nullable: false, comment: "Employee number."),
                    display_name = table.Column<string>(type: "character varying(200)", nullable: false, comment: "Display name; 'Anonymised Employee' after a GDPR erasure."),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "FALSE = left or anonymised."),
                    account_id = table.Column<Guid>(type: "uuid", nullable: true, comment: "The employee's account (iam.app_user.id), if any: the actor id of the audit trail."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_employee_snapshot", x => x.employee_id);
                },
                comment: "Read-only copy of the Identity employees, fed by EmployeeDirectoryChanged. Written only by procurement.apply_employees. Holds a display name (personal data, anonymised with the employee).");

            migrationBuilder.CreateTable(
                name: "part_snapshot",
                schema: "procurement",
                columns: table => new
                {
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id (catalog.part.id); no cross-module FK."),
                    brand_code = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Brand code, copied as text."),
                    oem_part_number = table.Column<string>(type: "character varying(40)", nullable: false, comment: "OEM part number."),
                    description = table.Column<string>(type: "character varying(300)", nullable: false, comment: "Part description."),
                    is_active = table.Column<bool>(type: "boolean", nullable: false, comment: "FALSE = archived in the catalogue."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_part_snapshot", x => x.part_id);
                },
                comment: "Read-only copy of the Inventory parts, fed by PartCatalogChanged. Written only by procurement.apply_parts.");

            migrationBuilder.CreateTable(
                name: "supplier_contact",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<long>(type: "bigint", nullable: false, comment: "Surrogate primary key.")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    supplier_id = table.Column<int>(type: "integer", nullable: false, comment: "Reference to procurement.supplier."),
                    full_name = table.Column<string>(type: "character varying(150)", nullable: false, comment: "PERSONAL DATA (GDPR). Name of the contact person."),
                    job_title = table.Column<string>(type: "character varying(100)", nullable: true, comment: "PERSONAL DATA (GDPR). Job title."),
                    email = table.Column<string>(type: "citext", nullable: true, comment: "PERSONAL DATA (GDPR). Personal business e-mail."),
                    phone = table.Column<string>(type: "character varying(30)", nullable: true, comment: "PERSONAL DATA (GDPR). Phone number."),
                    note = table.Column<string>(type: "character varying(500)", nullable: true, comment: "PERSONAL DATA (GDPR). Free note about the contact."),
                    anonymised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Set by procurement.anonymise_supplier_contact (GDPR Art. 17)."),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()"),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_supplier_contact", x => x.id);
                    table.CheckConstraint("ck_supplier_contact_email", "((email IS NULL) OR (email ~ '^[^@\\s]+@[^@\\s]+\\.[^@\\s]+$'::citext))");
                    table.ForeignKey(
                        name: "fk_supplier_contact_supplier",
                        column: x => x.supplier_id,
                        principalSchema: "procurement",
                        principalTable: "supplier",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                },
                comment: "Contact persons of suppliers. PERSONAL DATA (GDPR): left out of the audit trail, erased by procurement.anonymise_supplier_contact.");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_code_trgm",
                schema: "procurement",
                table: "supplier",
                column: "code")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "ix_supplier_name_trgm",
                schema: "procurement",
                table: "supplier",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "uq_supplier_code",
                schema: "procurement",
                table: "supplier",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "uq_supplier_name",
                schema: "procurement",
                table: "supplier",
                column: "name",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_archived",
                schema: "procurement",
                table: "supplier",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.CreateIndex(
                name: "ix_employee_snapshot_account",
                schema: "procurement",
                table: "employee_snapshot",
                column: "account_id",
                unique: true,
                filter: "account_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ix_supplier_contact_supplier",
                schema: "procurement",
                table: "supplier_contact",
                column: "supplier_id");

            migrationBuilder.SqlResource(typeof(SuppliersAsCatalogue).Assembly, "procurement/0007_suppliers_as_catalogue.sql");

            migrationBuilder.DropColumn(
                name: "is_active",
                schema: "procurement",
                table: "supplier");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "employee_snapshot",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "part_snapshot",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "supplier_contact",
                schema: "procurement");

            migrationBuilder.DropIndex(
                name: "ix_supplier_code_trgm",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropIndex(
                name: "ix_supplier_name_trgm",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropIndex(
                name: "uq_supplier_code",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropIndex(
                name: "uq_supplier_name",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_archived",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "procurement",
                table: "supplier");

            migrationBuilder.AlterTable(
                name: "supplier",
                schema: "procurement",
                comment: "OEM suppliers / distributors. Business contact data only (no personal data).",
                oldComment: "OEM suppliers and distributors. Company data only; their contact persons are personal data in procurement.supplier_contact.");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "updated_at",
                schema: "procurement",
                table: "supplier",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time of the last change (maintained by trigger).",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 9)
                .OldAnnotation("Relational:ColumnOrder", 54);

            migrationBuilder.AlterColumn<string>(
                name: "currency_code",
                schema: "procurement",
                table: "supplier",
                type: "character(3)",
                nullable: false,
                defaultValueSql: "'EUR'::bpchar",
                oldClrType: typeof(string),
                oldType: "character(3)",
                oldDefaultValueSql: "'EUR'::bpchar",
                oldComment: "ISO 4217 default currency of the supplier's prices (ref.currency).");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "created_at",
                schema: "procurement",
                table: "supplier",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time the record was created.",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 8)
                .OldAnnotation("Relational:ColumnOrder", 53);

            migrationBuilder.AlterColumn<string>(
                name: "code",
                schema: "procurement",
                table: "supplier",
                type: "character varying(20)",
                nullable: false,
                comment: "Business code (natural key).",
                oldClrType: typeof(string),
                oldType: "character varying(20)",
                oldComment: "Business key, e.g. CLAAS-PL; never changes after creation.");

            migrationBuilder.AddColumn<bool>(
                name: "is_active",
                schema: "procurement",
                table: "supplier",
                type: "boolean",
                nullable: false,
                defaultValueSql: "true",
                comment: "FALSE = deactivated, kept for history.")
                .Annotation("Relational:ColumnOrder", 7);

            migrationBuilder.AddUniqueConstraint(
                name: "uq_supplier_code",
                schema: "procurement",
                table: "supplier",
                column: "code");

            migrationBuilder.AddUniqueConstraint(
                name: "uq_supplier_name",
                schema: "procurement",
                table: "supplier",
                column: "name");
        }
    }
}
