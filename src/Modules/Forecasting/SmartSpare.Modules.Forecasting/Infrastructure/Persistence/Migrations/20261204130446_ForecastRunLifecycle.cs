using System;
using Microsoft.EntityFrameworkCore.Migrations;
using SmartSpare.Infrastructure.Persistence;

#nullable disable

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations
{
    /// <summary>
    /// The forecast run's lifecycle (PR 8g2b2, ADR 0035): the pending state, the scope with one active run per scope, the lease
    /// and the attempts; the transition functions and grants in <c>forecasting/0021</c>.
    /// </summary>
    internal partial class ForecastRunLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_run_finished",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed,pending")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "started_at",
                schema: "forecast",
                table: "forecast_run",
                type: "timestamp with time zone",
                nullable: true,
                defaultValueSql: "now()",
                comment: "Time the run was first claimed; NULL while it is pending (ADR 0035).",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldDefaultValueSql: "now()",
                oldComment: "Time of the started event.");

            migrationBuilder.AddColumn<short>(
                name: "attempts",
                schema: "forecast",
                table: "forecast_run",
                type: "smallint",
                nullable: false,
                defaultValue: (short)0,
                comment: "Times the run was claimed; a run interrupted three times is failed (ADR 0035).")
                .Annotation("Relational:ColumnOrder", 17);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "lease_expires_at",
                schema: "forecast",
                table: "forecast_run",
                type: "timestamp with time zone",
                nullable: true,
                comment: "When the lease ends unless the worker's heartbeat renews it; an expired lease lets the run be claimed again.")
                .Annotation("Relational:ColumnOrder", 16);

            migrationBuilder.AddColumn<string>(
                name: "lease_owner",
                schema: "forecast",
                table: "forecast_run",
                type: "character varying(100)",
                nullable: true,
                comment: "The worker that holds the running run's lease (ADR 0035).")
                .Annotation("Relational:ColumnOrder", 15);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "requested_at",
                schema: "forecast",
                table: "forecast_run",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time the run was requested.")
                .Annotation("Relational:ColumnOrder", 14);

            migrationBuilder.AddColumn<string>(
                name: "scope",
                schema: "forecast",
                table: "forecast_run",
                type: "character varying(20)",
                nullable: false,
                defaultValue: "all",
                comment: "What the run covers: all hubs today. At most one pending or running run per scope (uq_forecast_run_active, ADR 0035).")
                .Annotation("Relational:ColumnOrder", 13);

            migrationBuilder.CreateIndex(
                name: "uq_forecast_run_active",
                schema: "forecast",
                table: "forecast_run",
                column: "scope",
                unique: true,
                filter: "((status)::text = ANY (ARRAY['pending'::text, 'running'::text]))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_run_attempts",
                schema: "forecast",
                table: "forecast_run",
                sql: "(attempts >= 0)");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_run_finished",
                schema: "forecast",
                table: "forecast_run",
                sql: "(((status)::text = ANY (ARRAY['pending'::text, 'running'::text])) = (finished_at IS NULL))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_run_lease",
                schema: "forecast",
                table: "forecast_run",
                sql: "(((status)::text = 'running'::text) = ((lease_owner IS NOT NULL) AND (lease_expires_at IS NOT NULL)))");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_run_started",
                schema: "forecast",
                table: "forecast_run",
                sql: "(((status)::text = 'pending'::text) = (started_at IS NULL))");

            migrationBuilder.SqlResource(typeof(ForecastRunLifecycle).Assembly, "forecasting/0021_forecast_run_lifecycle.sql");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "uq_forecast_run_active",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_run_attempts",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_run_finished",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_run_lease",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropCheckConstraint(
                name: "ck_forecast_run_started",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "attempts",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "lease_expires_at",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "lease_owner",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "requested_at",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.DropColumn(
                name: "scope",
                schema: "forecast",
                table: "forecast_run");

            migrationBuilder.AlterDatabase()
                .Annotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .Annotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .Annotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .Annotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .Annotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed")
                .OldAnnotation("Npgsql:Enum:forecast.forecast_method", "zero,ma3,ses,croston,sba,fasttree,naive,snaive,tsb,tsb_fasttree")
                .OldAnnotation("Npgsql:Enum:forecast.model_status", "training,candidate,active,retired,rejected")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_kind", "transfer,purchase")
                .OldAnnotation("Npgsql:Enum:forecast.recommendation_status", "open,accepted,overridden,rejected,expired")
                .OldAnnotation("Npgsql:Enum:forecast.run_status", "running,succeeded,failed,pending");

            migrationBuilder.AlterColumn<DateTimeOffset>(
                name: "started_at",
                schema: "forecast",
                table: "forecast_run",
                type: "timestamp with time zone",
                nullable: false,
                defaultValueSql: "now()",
                comment: "Time of the started event.",
                oldClrType: typeof(DateTimeOffset),
                oldType: "timestamp with time zone",
                oldNullable: true,
                oldDefaultValueSql: "now()",
                oldComment: "Time the run was first claimed; NULL while it is pending (ADR 0035).");

            migrationBuilder.AddCheckConstraint(
                name: "ck_forecast_run_finished",
                schema: "forecast",
                table: "forecast_run",
                sql: "((status = 'running'::forecast.run_status) = (finished_at IS NULL))");
        }
    }
}
