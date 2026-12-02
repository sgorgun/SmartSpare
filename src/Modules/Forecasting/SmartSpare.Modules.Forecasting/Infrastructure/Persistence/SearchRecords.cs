using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One run of the hyperparameter search (STAGE_8_PLAN 15.1, PR 8f2b1): its seed and trial count, the chosen trial, and when
/// it ran. Its trials and the learning curve of the chosen set hang off it.
/// </summary>
internal sealed class HyperparameterSearchRun
{
    public int Id { get; set; }

    public int Seed { get; set; }

    public int TrialCount { get; set; }

    public int? ChosenTrial { get; set; }

    public int SeriesCount { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    public DateTimeOffset? FinishedAt { get; set; }
}

/// <summary>One trial of a search: its hyperparameters and its scores on the validation origins.</summary>
internal sealed class HyperparameterTrial
{
    public int SearchId { get; set; }

    public int Trial { get; set; }

    public int Trees { get; set; }

    public int Leaves { get; set; }

    public int MinExamplesPerLeaf { get; set; }

    public decimal LearningRate { get; set; }

    public decimal TweediePower { get; set; }

    public decimal ValidationRmsse { get; set; }

    public decimal ValidationMase { get; set; }

    public decimal Seconds { get; set; }
}

/// <summary>One point of the learning curve of a search's chosen set: the tree count, the validation RMSSE and the training RMSE.</summary>
internal sealed class LearningCurvePoint
{
    public int SearchId { get; set; }

    public int Trees { get; set; }

    public decimal ValidationRmsse { get; set; }

    public decimal TrainingRmse { get; set; }

    public decimal ValidationRmse { get; set; }
}

/// <summary><c>forecast.hyperparameter_search</c>; grants in <c>db/sql/forecasting/0013_hyperparameter_search.sql</c>.</summary>
internal sealed class HyperparameterSearchRunConfiguration : IEntityTypeConfiguration<HyperparameterSearchRun>
{
    public void Configure(EntityTypeBuilder<HyperparameterSearchRun> builder)
    {
        builder.ToTable("hyperparameter_search", "forecast", t =>
        {
            t.HasComment("A run of the seeded random search over the FastTree hyperparameters, scored on the validation origins (STAGE_8_PLAN 15.1).");
            t.HasCheckConstraint("ck_hyperparameter_search_trials", "trial_count >= 1");
        });
        builder.HasKey(x => x.Id).HasName("pk_hyperparameter_search");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("integer").UseIdentityByDefaultColumn().HasComment("Search id.");
        builder.Property(x => x.Seed).HasColumnName("seed").HasColumnOrder(1).HasColumnType("integer").HasComment("Seed of the trial draw and of every training.");
        builder.Property(x => x.TrialCount).HasColumnName("trial_count").HasColumnOrder(2).HasColumnType("integer").HasComment("Trials run; trial 0 is ADR 0034's set.");
        builder.Property(x => x.ChosenTrial).HasColumnName("chosen_trial").HasColumnOrder(3).HasColumnType("integer").HasComment("Trial with the lowest validation RMSSE (ties to fewer trees); NULL while running.");
        builder.Property(x => x.SeriesCount).HasColumnName("series_count").HasColumnOrder(4).HasColumnType("integer").HasComment("Series the trials were scored on.");
        builder.Property(x => x.StartedAt).HasColumnName("started_at").HasColumnOrder(5).HasColumnType("timestamp with time zone").HasComment("When the search started.");
        builder.Property(x => x.FinishedAt).HasColumnName("finished_at").HasColumnOrder(6).HasColumnType("timestamp with time zone").HasComment("When it finished; NULL while running.");
    }
}

/// <summary><c>forecast.hyperparameter_trial</c>.</summary>
internal sealed class HyperparameterTrialConfiguration : IEntityTypeConfiguration<HyperparameterTrial>
{
    public void Configure(EntityTypeBuilder<HyperparameterTrial> builder)
    {
        builder.ToTable("hyperparameter_trial", "forecast", t =>
            t.HasComment("One trial of a hyperparameter search with its scores on the validation origins 1-6 (STAGE_8_PLAN 15.1, 15.15)."));
        builder.HasKey(x => new { x.SearchId, x.Trial }).HasName("pk_hyperparameter_trial");
        builder.Property(x => x.SearchId).HasColumnName("search_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Search.");
        builder.Property(x => x.Trial).HasColumnName("trial").HasColumnOrder(1).HasColumnType("integer").HasComment("Trial number; 0 is ADR 0034's set.");
        builder.Property(x => x.Trees).HasColumnName("trees").HasColumnOrder(2).HasColumnType("integer").HasComment("Number of trees.");
        builder.Property(x => x.Leaves).HasColumnName("leaves").HasColumnOrder(3).HasColumnType("integer").HasComment("Leaves per tree.");
        builder.Property(x => x.MinExamplesPerLeaf).HasColumnName("min_examples_per_leaf").HasColumnOrder(4).HasColumnType("integer").HasComment("Minimum examples per leaf.");
        builder.Property(x => x.LearningRate).HasColumnName("learning_rate").HasColumnOrder(5).HasColumnType("numeric(8,4)").HasComment("Learning rate.");
        builder.Property(x => x.TweediePower).HasColumnName("tweedie_power").HasColumnOrder(6).HasColumnType("numeric(4,2)").HasComment("Tweedie variance power.");
        builder.Property(x => x.ValidationRmsse).HasColumnName("validation_rmsse").HasColumnOrder(7).HasColumnType("numeric(10,4)").HasComment("Series-weighted mean RMSSE on the validation origins.");
        builder.Property(x => x.ValidationMase).HasColumnName("validation_mase").HasColumnOrder(8).HasColumnType("numeric(10,4)").HasComment("Series-weighted mean MASE on the validation origins.");
        builder.Property(x => x.Seconds).HasColumnName("seconds").HasColumnOrder(9).HasColumnType("numeric(10,1)").HasComment("Time the trial took.");
        builder.HasOne<HyperparameterSearchRun>().WithMany().HasForeignKey(x => x.SearchId)
            .HasConstraintName("fk_hyperparameter_trial_search").OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary><c>forecast.learning_curve</c>.</summary>
internal sealed class LearningCurvePointConfiguration : IEntityTypeConfiguration<LearningCurvePoint>
{
    public void Configure(EntityTypeBuilder<LearningCurvePoint> builder)
    {
        builder.ToTable("learning_curve", "forecast", t =>
            t.HasComment("Learning curve of a search's chosen set per tree count: validation RMSSE and RMSE, and RMSE on the training rows (STAGE_8_PLAN 15.1)."));
        builder.HasKey(x => new { x.SearchId, x.Trees }).HasName("pk_learning_curve");
        builder.Property(x => x.SearchId).HasColumnName("search_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Search.");
        builder.Property(x => x.Trees).HasColumnName("trees").HasColumnOrder(1).HasColumnType("integer").HasComment("Number of trees.");
        builder.Property(x => x.ValidationRmsse).HasColumnName("validation_rmsse").HasColumnOrder(2).HasColumnType("numeric(10,4)").HasComment("Series-weighted mean RMSSE on the validation origins.");
        builder.Property(x => x.TrainingRmse).HasColumnName("training_rmse").HasColumnOrder(3).HasColumnType("numeric(12,4)").HasComment("RMSE on the training rows of the last validation origin, in units.");
        builder.Property(x => x.ValidationRmse).HasColumnName("validation_rmse").HasColumnOrder(4).HasColumnType("numeric(12,4)").HasComment("RMSE on the forecast rows of the last validation origin, in units.");
        builder.HasOne<HyperparameterSearchRun>().WithMany().HasForeignKey(x => x.SearchId)
            .HasConstraintName("fk_learning_curve_search").OnDelete(DeleteBehavior.Cascade);
    }
}
