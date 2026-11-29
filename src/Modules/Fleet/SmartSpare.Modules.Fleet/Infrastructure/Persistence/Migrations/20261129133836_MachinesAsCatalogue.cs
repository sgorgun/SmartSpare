using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;
using SmartSpare.Modules.Fleet.Domain.Machines;

#nullable disable

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// Machines on the shared catalogue mechanism (PR 7l2b, STAGE_7_PLAN 3.5, ADR 0025 amendment): name, fleet label and the
    /// archive columns; then <c>fleet/0018</c> backfills them and adds the triggers (archived = decommissioned) and the
    /// in-service rules; then the indexes and CHECKs.
    /// </summary>
    internal partial class MachinesAsCatalogue : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterTable(
                name: "machine",
                schema: "fleet",
                comment: "Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger; archived = decommissioned.",
                oldComment: "Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger.");

            migrationBuilder.AlterColumn<MachineStatus>(
                name: "status",
                schema: "fleet",
                table: "machine",
                type: "fleet.machine_status",
                nullable: false,
                defaultValueSql: "'active'::fleet.machine_status",
                comment: "active, inactive (idle, e.g. out of season) or decommissioned (= archived).",
                oldClrType: typeof(MachineStatus),
                oldType: "fleet.machine_status",
                oldDefaultValueSql: "'active'::fleet.machine_status",
                oldComment: "Workflow status (state machine guarded by trigger).");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "archived_at",
                schema: "fleet",
                table: "machine",
                type: "timestamp with time zone",
                nullable: true)
                .Annotation("Relational:ColumnOrder", 16);

            migrationBuilder.AddColumn<Guid>(
                name: "archived_by",
                schema: "fleet",
                table: "machine",
                type: "uuid",
                nullable: true,
                comment: "User who archived the record (iam.app_user).")
                .Annotation("Relational:ColumnOrder", 17);

            migrationBuilder.AddColumn<string>(
                name: "fleet_label",
                schema: "fleet",
                table: "machine",
                type: "character varying(40)",
                nullable: true,
                comment: "The customer's own name for the machine, e.g. Combine #2; unique per customer when set; shown instead of the name.")
                .Annotation("Relational:ColumnOrder", 14);

            migrationBuilder.AddColumn<bool>(
                name: "is_archived",
                schema: "fleet",
                table: "machine",
                type: "boolean",
                nullable: false,
                defaultValueSql: "false",
                comment: "Archived = decommissioned (ck_machine_archived_decommissioned).")
                .Annotation("Relational:ColumnOrder", 15);

            migrationBuilder.AddColumn<string>(
                name: "name",
                schema: "fleet",
                table: "machine",
                type: "character varying(200)",
                nullable: false,
                defaultValue: "",
                comment: "Model name and year, e.g. Lexion 8700 (2022); set by the database, never by a client.")
                .Annotation("Relational:ColumnOrder", 13);

            // Backfills names and archive state, then the name, archive-status, guard, permission and reference triggers and
            // the in-service rules of readings, due maintenance and the card view.
            migrationBuilder.SqlResource(typeof(MachinesAsCatalogue).Assembly, "fleet/0018_machines_as_catalogue.sql");

            migrationBuilder.CreateIndex(
                name: "ix_machine_name_trgm",
                schema: "fleet",
                table: "machine",
                column: "name")
                .Annotation("Npgsql:IndexMethod", "gin")
                .Annotation("Npgsql:IndexOperators", new[] { "gin_trgm_ops" });

            migrationBuilder.CreateIndex(
                name: "uq_machine_customer_fleet_label",
                schema: "fleet",
                table: "machine",
                columns: new[] { "customer_id", "fleet_label" },
                unique: true,
                filter: "(fleet_label IS NOT NULL)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_archived",
                schema: "fleet",
                table: "machine",
                sql: "((is_archived AND (archived_at IS NOT NULL)) OR ((NOT is_archived) AND (archived_at IS NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_archived_decommissioned",
                schema: "fleet",
                table: "machine",
                sql: "(is_archived = (status = 'decommissioned'::fleet.machine_status))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_machine_fleet_label",
                schema: "fleet",
                table: "machine",
                sql: "((fleet_label IS NULL) OR (length(btrim((fleet_label)::text)) >= 1))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_machine_name_trgm",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropIndex(
                name: "uq_machine_customer_fleet_label",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_archived",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_archived_decommissioned",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropCheckConstraint(
                name: "ck_machine_fleet_label",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropColumn(
                name: "archived_at",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropColumn(
                name: "archived_by",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropColumn(
                name: "fleet_label",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropColumn(
                name: "is_archived",
                schema: "fleet",
                table: "machine");

            migrationBuilder.DropColumn(
                name: "name",
                schema: "fleet",
                table: "machine");

            migrationBuilder.AlterTable(
                name: "machine",
                schema: "fleet",
                comment: "Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger.",
                oldComment: "Registered machine (installed base). current_engine_hours is maintained by the engine-hour reading trigger; archived = decommissioned.");

            migrationBuilder.AlterColumn<MachineStatus>(
                name: "status",
                schema: "fleet",
                table: "machine",
                type: "fleet.machine_status",
                nullable: false,
                defaultValueSql: "'active'::fleet.machine_status",
                comment: "Workflow status (state machine guarded by trigger).",
                oldClrType: typeof(MachineStatus),
                oldType: "fleet.machine_status",
                oldDefaultValueSql: "'active'::fleet.machine_status",
                oldComment: "active, inactive (idle, e.g. out of season) or decommissioned (= archived).");
        }
    }
}
