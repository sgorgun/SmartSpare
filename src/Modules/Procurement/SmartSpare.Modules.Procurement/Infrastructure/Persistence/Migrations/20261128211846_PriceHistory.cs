using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using NpgsqlTypes;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Prices as an append-only history (ADR 0030, PR 7k1): valid_from, currency and audit columns; <c>procurement/0006</c>
    /// backfills them, adds the currency keys, immutability and <c>price_at</c>; then the daterange column goes and the
    /// unique index on (supplier_part_id, valid_from) is created.
    /// </summary>
    internal partial class PriceHistory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "supplier_price",
                schema: "procurement",
                comment: "Supplier purchase price history, append-only: the price at a date is the row with the latest valid_from on or before it (ADR 0030).",
                oldComment: "Supplier purchase price history; non-overlapping validity periods per supplier-part (EXCLUDE USING gist).");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "created_at",
                schema: "procurement",
                table: "supplier_price",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()")
                .Annotation("Relational:ColumnOrder", 5);

            migrationBuilder.AddColumn<Guid>(
                name: "created_by",
                schema: "procurement",
                table: "supplier_price",
                type: "uuid",
                nullable: true,
                comment: "User who entered the price (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 6);

            migrationBuilder.AddColumn<string>(
                name: "currency_code",
                schema: "procurement",
                table: "supplier_price",
                type: "character(3)",
                nullable: false,
                defaultValue: "",
                comment: "ISO 4217 currency of the price (ref.currency); no conversion.")
                .Annotation("Relational:ColumnOrder", 4);

            migrationBuilder.AddColumn<DateOnly>(
                name: "valid_from",
                schema: "procurement",
                table: "supplier_price",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1),
                comment: "First day the price applies; it applies until a row with a later valid_from.")
                .Annotation("Relational:ColumnOrder", 2);

            migrationBuilder.SqlResource(typeof(PriceHistory).Assembly, "procurement/0006_price_history.sql");

            migrationBuilder.DropCheckConstraint(
                name: "ck_supplier_price_range",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.DropColumn(
                name: "valid_during",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.CreateIndex(
                name: "uq_supplier_price_from",
                schema: "procurement",
                table: "supplier_price",
                columns: new[] { "supplier_part_id", "valid_from" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_supplier_price_from",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.DropColumn(
                name: "created_at",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.DropColumn(
                name: "created_by",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.DropColumn(
                name: "currency_code",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.DropColumn(
                name: "valid_from",
                schema: "procurement",
                table: "supplier_price");

            migrationBuilder.AlterTable(
                name: "supplier_price",
                schema: "procurement",
                comment: "Supplier purchase price history; non-overlapping validity periods per supplier-part (EXCLUDE USING gist).",
                oldComment: "Supplier purchase price history, append-only: the price at a date is the row with the latest valid_from on or before it (ADR 0030).");

            migrationBuilder.AddColumn<NpgsqlRange<DateOnly>>(
                name: "valid_during",
                schema: "procurement",
                table: "supplier_price",
                type: "daterange",
                nullable: false,
                defaultValue: new NpgsqlTypes.NpgsqlRange<System.DateOnly>(new DateOnly(1, 1, 1), false, new DateOnly(1, 1, 1), false),
                comment: "Validity period [from, to); open upper bound = valid until further notice.")
                .Annotation("Relational:ColumnOrder", 2);

            migrationBuilder.AddCheckConstraint(
                name: "ck_supplier_price_range",
                schema: "procurement",
                table: "supplier_price",
                sql: "((NOT isempty(valid_during)) AND (lower(valid_during) IS NOT NULL))");
        }
    }
}
