using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Part suppliers maintained through the API (PR 7k3a, ADR 0030): archive columns, one active primary per part, then
    /// <c>procurement/0009</c> with the permission, guard, price and purchase-order line triggers.
    /// </summary>
    internal partial class PartSuppliers : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_supplier_part_preferred",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.AlterColumn<bool>(
                name: "is_preferred",
                schema: "procurement",
                table: "supplier_part",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "The part's primary supplier (at most one active per part); its lead time is the part's lead time for stage 8 (ADR 0030).",
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValueSql: "false",
                oldComment: "Preferred supplier used for automatic PO drafts (max. one per part).");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "procurement",
                table: "supplier_part",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 11);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "procurement",
                table: "supplier_part",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 12);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "procurement",
                table: "supplier_part",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived instead of deleted: purchase-order lines refer to it; never primary, offered no more (SS500).")
                .Annotation("Relational:ColumnOrder", 10);

            migrationBuilder.AddColumn<uint>(
                name: "xmin",
                schema: "procurement",
                table: "supplier_part",
                type: "xid",
                rowVersion: true,
                nullable: false,
                defaultValue: 0u);

            migrationBuilder.CreateIndex(
                name: "uq_supplier_part_preferred",
                schema: "procurement",
                table: "supplier_part",
                column: "part_id",
                unique: true,
                filter: "is_preferred AND NOT is_archived");

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_part_archived",
                schema: "procurement",
                table: "supplier_part",
                sql: "((NOT is_archived) OR (NOT is_preferred))");

            migrationBuilder.SqlResource(typeof(PartSuppliers).Assembly, "procurement/0009_part_suppliers.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_supplier_part_preferred",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_part_archived",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.DropColumn(
                name: "xmin",
                schema: "procurement",
                table: "supplier_part");

            migrationBuilder.AlterColumn<bool>(
                name: "is_preferred",
                schema: "procurement",
                table: "supplier_part",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Preferred supplier used for automatic PO drafts (max. one per part).",
                oldClrType: typeof(bool),
                oldType: "boolean",
                oldDefaultValueSql: "false",
                oldComment: "The part's primary supplier (at most one active per part); its lead time is the part's lead time for stage 8 (ADR 0030).");

            migrationBuilder.CreateIndex(
                name: "uq_supplier_part_preferred",
                schema: "procurement",
                table: "supplier_part",
                column: "part_id",
                unique: true,
                filter: "is_preferred");
        }
    }
}
