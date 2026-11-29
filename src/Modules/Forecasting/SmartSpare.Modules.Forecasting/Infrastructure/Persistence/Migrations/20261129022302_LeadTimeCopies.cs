using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Forecasting's lead-time copies (PR 7k3c2, ADR 0030 decision 4), then <c>forecasting/0005</c> with the grants and the apply functions.
    /// </summary>
    internal partial class LeadTimeCopies : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lead_time_default_copy",
                schema: "forecast",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Always 1: one default."),
                    default_lead_time_days = table.Column<short>(type: "smallint", nullable: false, comment: "Default lead time in days."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_time_default_copy", x => x.id);
                    table.CheckConstraint("ck_lead_time_default_copy_days", "((default_lead_time_days >= 1) AND (default_lead_time_days <= 365))");
                    table.CheckConstraint("ck_lead_time_default_copy_single", "(id = 1)");
                },
                comment: "Read-only copy of Procurement's default lead time, fed by LeadTimeDefaultChanged. Written only by forecast.apply_lead_time_default.");

            migrationBuilder.CreateTable(
                name: "primary_supplier_copy",
                schema: "forecast",
                columns: table => new
                {
                    part_id = table.Column<long>(type: "bigint", nullable: false, comment: "Inventory part id; no cross-module FK."),
                    supplier_id = table.Column<int>(type: "integer", nullable: true, comment: "Procurement supplier id of the primary supplier; NULL = none."),
                    lead_time_days = table.Column<short>(type: "smallint", nullable: true, comment: "Lead time of the primary supplier in days; NULL = none (the default applies)."),
                    source_occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, comment: "OccurredAt of the event that wrote the row; older events are ignored."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change.")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_primary_supplier_copy", x => x.part_id);
                    table.CheckConstraint("ck_primary_supplier_copy_lead_time", "((lead_time_days IS NULL) OR ((lead_time_days >= 1) AND (lead_time_days <= 365)))");
                },
                comment: "Read-only copy of each part's primary supplier and lead time in Procurement, fed by PrimarySupplierChanged. Written only by forecast.apply_primary_suppliers.");

            migrationBuilder.SqlResource(typeof(LeadTimeCopies).Assembly, "forecasting/0005_lead_time_copies.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lead_time_default_copy",
                schema: "forecast");

            migrationBuilder.DropTable(
                name: "primary_supplier_copy",
                schema: "forecast");
        }
    }
}
