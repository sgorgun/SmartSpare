using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace SmartSpare.Infrastructure.Persistence.Platform.Migrations
{
    /// <summary>ISO 4217 currencies as Platform reference data (ADR 0030, PR 7k1), seeded.</summary>
    public partial class Currencies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "currency",
                schema: "ref",
                columns: table => new
                {
                    code = table.Column<string>(type: "character(3)", nullable: false, comment: "ISO 4217 alphabetic code, e.g. EUR."),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false, comment: "Display name."),
                    minor_units = table.Column<short>(type: "smallint", nullable: false, comment: "ISO 4217 minor units (decimals), e.g. 2 for EUR.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_currency", x => x.code);
                    table.CheckConstraint("ck_currency_code", "code ~ '^[A-Z]{3}$'");
                    table.CheckConstraint("ck_currency_minor_units", "minor_units BETWEEN 0 AND 4");
                },
                comment: "ISO 4217 currencies that prices and purchase orders may use (ADR 0030); no exchange rates are kept.");

            migrationBuilder.SqlResource(typeof(Currencies).Assembly, "platform/seed_currencies.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "currency",
                schema: "ref");
        }
    }
}
