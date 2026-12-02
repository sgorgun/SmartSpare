using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The publication state of the catalogue's demand keys (PR 8c2a, ADR 0034 decision 1): marked dirty by every analogue
    /// write and published by <c>inventory.demand-publish</c> as <c>PartDemandKeysChanged</c> (<c>inventory/0040</c>).
    /// </summary>
    internal partial class DemandKeyPublication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "demand_key_publication",
                schema: "inventory",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Always 1: the catalogue has one set of demand keys."),
                    revision = table.Column<long>(type: "bigint", nullable: false, defaultValue: 0L, comment: "Revision of the last published set; the copy applies only a newer one."),
                    dirty_since = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Since when the keys have changes not yet published; NULL = published."),
                    published_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true, comment: "Time of the last publication.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_demand_key_publication", x => x.id);
                    table.CheckConstraint("ck_demand_key_publication_revision", "(revision >= 0)");
                    table.CheckConstraint("ck_demand_key_publication_single", "(id = 1)");
                },
                comment: "Publication state of the catalogue's demand keys (ADR 0034): one row, dirty since an analogue link changed; published as PartDemandKeysChanged with the next revision by inventory.demand-publish.");

            migrationBuilder.SqlResource(typeof(DemandKeyPublication).Assembly, "inventory/0040_demand_key_publication.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "demand_key_publication",
                schema: "inventory");
        }
    }
}
