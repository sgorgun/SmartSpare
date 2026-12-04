using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Configurations;

/// <summary><c>forecast.forecast_run</c> as created by V016 (names, types, constraints and comments unchanged).</summary>
internal sealed class ForecastRunConfiguration : IEntityTypeConfiguration<ForecastRun>
{
    public void Configure(EntityTypeBuilder<ForecastRun> builder)
    {
        builder.ToTable("forecast_run", "forecast", t =>
        {
            t.HasComment("One execution of the forecasting pipeline (Quartz.NET weekly or user-triggered, horizon 4-12 weeks).");
            t.HasCheckConstraint("ck_forecast_run_error", "((status = 'failed'::forecast.run_status) = (error_message IS NOT NULL))");
            // ADR 0035: the migration adds 'pending' outside its transaction first, so these can use the new value.
            t.HasCheckConstraint("ck_forecast_run_finished", "((status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status])) = (finished_at IS NULL))");
            t.HasCheckConstraint("ck_forecast_run_started", "((status = 'pending'::forecast.run_status) = (started_at IS NULL))");
            t.HasCheckConstraint("ck_forecast_run_lease", "((status = 'running'::forecast.run_status) = ((lease_owner IS NOT NULL) AND (lease_expires_at IS NOT NULL)))");
            t.HasCheckConstraint("ck_forecast_run_attempts", "(attempts >= 0)");
            t.HasCheckConstraint("ck_forecast_run_first_week_monday", "(EXTRACT(isodow FROM first_week) = (1)::numeric)");
            t.HasCheckConstraint("ck_forecast_run_horizon", "((horizon_weeks >= 4) AND (horizon_weeks <= 12))");
            t.HasCheckConstraint("ck_forecast_run_timeline", "((finished_at IS NULL) OR (finished_at >= started_at))");
            // Source text of V008: the catalogue form of IN (...) on varchar does not round-trip.
            t.HasCheckConstraint("ck_forecast_run_trigger", "triggered_by IN ('scheduler', 'user')");
            t.HasCheckConstraint("ck_forecast_run_user", "(((triggered_by)::text = 'scheduler'::text) OR (requested_by IS NOT NULL))");
        });

        builder.HasKey(x => x.Id).HasName("pk_forecast_run");

        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("bigint").UseIdentityByDefaultColumn().HasComment("Surrogate primary key.");
        builder.Property(x => x.ModelVersionId).HasColumnName("model_version_id").HasColumnOrder(1).HasColumnType("integer")
            .HasComment("A class version of the training the run served (every class version of a training shares its model file); NULL until the run has computed.");
        builder.Property(x => x.Status).HasColumnName("status").HasColumnOrder(2).HasDefaultValueSql("'running'::forecast.run_status").HasComment("Workflow status (state machine guarded by trigger).").ValueGeneratedNever();
        builder.Property(x => x.HorizonWeeks).HasColumnName("horizon_weeks").HasColumnOrder(3).HasColumnType("smallint");
        builder.Property(x => x.FirstWeek).HasColumnName("first_week").HasColumnOrder(4).HasColumnType("date");
        builder.Property(x => x.TriggeredBy).HasColumnName("triggered_by").HasColumnOrder(5).HasColumnType("character varying(10)");
        builder.Property(x => x.RequestedBy).HasColumnName("requested_by").HasColumnOrder(6).HasColumnType("uuid").HasComment("User who created the record (iam.app_user).");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time the run was first claimed; NULL while it is pending (ADR 0035).");
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasComment("Time of the finished event.");
        builder.Property(x => x.ErrorMessage).HasColumnName("error_message").HasColumnOrder(9).HasColumnType("text");
        builder.Property(x => x.Timings).HasColumnName("timings").HasColumnOrder(10).HasColumnType("jsonb")
            .HasComment("Phase timings in milliseconds (read, features, inference, plan, write; NFR02, STAGE_8_PLAN 7).");
        builder.Property(x => x.SeriesCount).HasColumnName("series_count").HasColumnOrder(11).HasColumnType("integer")
            .HasComment("Series (hub x demand key) the run forecast.");
        builder.Property(x => x.PlanningSnapshotId).HasColumnName("planning_snapshot_id").HasColumnOrder(12).HasColumnType("bigint")
            .HasComment("The planning snapshot whose stock and maintenance inputs the run used (ADR 0034 decision 1).");
        builder.Property(x => x.Scope).HasColumnName("scope").HasColumnOrder(13).HasColumnType("character varying(20)").HasDefaultValue("all")
            .HasComment("What the run covers: all hubs today. At most one pending or running run per scope (uq_forecast_run_active, ADR 0035).");
        builder.Property(x => x.RequestedAt).HasColumnName("requested_at").HasColumnOrder(14).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()")
            .HasComment("Time the run was requested.");
        builder.Property(x => x.LeaseOwner).HasColumnName("lease_owner").HasColumnOrder(15).HasColumnType("character varying(100)")
            .HasComment("The worker that holds the running run's lease (ADR 0035).");
        builder.Property(x => x.LeaseExpiresAt).HasColumnName("lease_expires_at").HasColumnOrder(16).HasColumnType("timestamp with time zone")
            .HasComment("When the lease ends unless the worker's heartbeat renews it; an expired lease lets the run be claimed again.");
        builder.Property(x => x.Attempts).HasColumnName("attempts").HasColumnOrder(17).HasColumnType("smallint").HasDefaultValue((short)0)
            .HasComment("Times the run was claimed; a run interrupted three times is failed (ADR 0035).");
        // fk_forecast_run_user -> iam.app_user removed: cross-module FK (ADR 0011, MODULE_MAPPING section 2).

        builder.HasOne<MlModelVersion>().WithMany()
            .HasForeignKey(x => x.ModelVersionId)
            .HasPrincipalKey(x => x.Id)
            .HasConstraintName("fk_forecast_run_model").OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(x => x.StartedAt).HasDatabaseName("ix_forecast_run_latest").IsDescending(true).HasFilter("(status = 'succeeded'::forecast.run_status)");
        builder.HasIndex(x => x.ModelVersionId).HasDatabaseName("ix_forecast_run_model");
        builder.HasIndex(x => x.Scope).IsUnique().HasDatabaseName("uq_forecast_run_active")
            .HasFilter("(status = ANY (ARRAY['pending'::forecast.run_status, 'running'::forecast.run_status]))");
        builder.HasOne<PlanningSnapshot>().WithMany().HasForeignKey(x => x.PlanningSnapshotId)
            .HasConstraintName("fk_forecast_run_snapshot").OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(x => x.RequestedBy).HasDatabaseName("ix_forecast_run_user");
    }
}
