using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Procurement's warehouse copy (ADR 0029) and the approval threshold per currency (STAGE_7_PLAN 14.12, PR 7o1a); the
    /// grants, the write function, the seed row and the triggers: <c>procurement/0014</c>.
    /// </summary>
    internal partial class WarehouseCopyAndThresholds : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "approval_threshold",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Surrogate primary key (the audit trail names the record by it).")
                        .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityByDefaultColumn),
                    currency_code = table.Column<string>(type: "character(3)", nullable: false, comment: "ISO 4217 currency (ref.currency); one threshold per currency."),
                    amount = table.Column<decimal>(type: "numeric(14,2)", nullable: false, comment: "Orders with a total above this amount need approval by someone other than their author."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change (maintained by trigger)."),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_approval_threshold", x => x.id);
                    table.CheckConstraint("ck_approval_threshold_amount", "(amount > (0)::numeric)");
                    table.CheckConstraint("ck_approval_threshold_currency", "(currency_code ~ '^[A-Z]{3}$'::text)");
                },
                comment: "The approval threshold of a purchase order per currency (no FX): above it an order needs approval; a currency without a row always does.");

            migrationBuilder.CreateTable(
                name: "warehouse_snapshot",
                schema: "procurement",
                columns: table => new
                {
                    warehouse_id = table.Column<short>(type: "smallint", nullable: false, comment: "Inventory warehouse id (inventory.warehouse.id); no cross-module FK."),
                    code = table.Column<string>(type: "character varying(10)", nullable: false, comment: "Warehouse code, e.g. KLP."),
                    name = table.Column<string>(type: "character varying(120)", nullable: false, comment: "Warehouse name."),
                    is_archived = table.Column<bool>(type: "boolean", nullable: false, comment: "TRUE = archived in Inventory; no new purchase order may use it (SS500)."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_warehouse_snapshot", x => x.warehouse_id);
                },
                comment: "Read-only copy of the Inventory warehouses, fed by WarehouseCatalogChanged. Written only by procurement.apply_warehouses.");

            migrationBuilder.CreateIndex(
                name: "uq_approval_threshold_currency",
                schema: "procurement",
                table: "approval_threshold",
                column: "currency_code",
                unique: true);

            migrationBuilder.SqlResource(typeof(WarehouseCopyAndThresholds).Assembly, "procurement/0014_warehouse_copy_and_thresholds.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "approval_threshold",
                schema: "procurement");

            migrationBuilder.DropTable(
                name: "warehouse_snapshot",
                schema: "procurement");
        }
    }
}
