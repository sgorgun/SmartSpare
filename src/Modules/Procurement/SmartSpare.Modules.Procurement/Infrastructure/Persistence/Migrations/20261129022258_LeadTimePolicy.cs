using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The default lead time (PR 7k3c2, ADR 0030 decision 4): <c>procurement.lead_time_policy</c>, then <c>procurement/0010</c> with the seed row and the triggers.
    /// </summary>
    internal partial class LeadTimePolicy : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "lead_time_policy",
                schema: "procurement",
                columns: table => new
                {
                    id = table.Column<short>(type: "smallint", nullable: false, comment: "Always 1: one policy."),
                    default_lead_time_days = table.Column<short>(type: "smallint", nullable: false, comment: "Lead time in days of a part without a primary supplier (1 to 365)."),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false, defaultValueSql: "now()", comment: "Time of the last change (maintained by trigger)."),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_lead_time_policy", x => x.id);
                    table.CheckConstraint("ck_lead_time_policy_days", "((default_lead_time_days >= 1) AND (default_lead_time_days <= 365))");
                    table.CheckConstraint("ck_lead_time_policy_single", "(id = 1)");
                },
                comment: "The default lead time of a part without a primary supplier (ADR 0030); exactly one row.");

            migrationBuilder.SqlResource(typeof(LeadTimePolicy).Assembly, "procurement/0010_lead_time_policy.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "lead_time_policy",
                schema: "procurement");
        }
    }
}
