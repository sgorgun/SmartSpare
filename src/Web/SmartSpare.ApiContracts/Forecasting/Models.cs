using System.ComponentModel;
using FluentValidation;

namespace SmartSpare.ApiContracts.Forecasting;

/// <summary>A forecasting model version (one per demand class and training; ADR 0034).</summary>
public sealed record ModelVersionSummary(
    [property: Description("Model version id.")] int Id,
    [property: Description("Version label: v{training}.{class}.")] string VersionLabel,
    [property: Description("Algorithm: fasttree.")] string Algorithm,
    [property: Description("Demand class the version serves: SMOOTH, ERRATIC, INTERMITTENT, LUMPY.")] string? DemandClass,
    [property: Description("training, candidate, active, retired or rejected.")] string Status,
    [property: Description("Mean RMSSE of the model on the validation origins (where promotion is decided).")] decimal? ValidationRmsse,
    [property: Description("Mean MASE of the model on the validation origins.")] decimal? ValidationMase,
    [property: Description("When it was trained.")] DateTimeOffset? TrainedAt,
    [property: Description("When it became active, if it did.")] DateTimeOffset? PromotedAt,
    [property: Description("Pinned: its file is never removed by retention (ADR 0034 amendment 4).")] bool IsPinned,
    [property: Description("SHA-256 of the model over the zip's entries; the same data and seed give the same hash.")] string? ModelSha256,
    [property: Description("Series of the version's class in its backtest.")] int? SeriesCount = null,
    [property: Description("Share of those series whose method chosen on validation uses the model: the model alone or the TSB + model mean (STAGE_8_PLAN 15.16).")] decimal? MlShare = null,
    [property: Description("Fewer than 30 series: a small sample, cited only with that caveat.")] bool SmallSample = false);

/// <summary>How many series of the version's class chose a method on validation (STAGE_8_PLAN 15.16).</summary>
public sealed record ModelMethodChoice(
    [property: Description("Method: zero, naive, snaive, ma3, ses, croston, sba, tsb, fasttree or tsb_fasttree.")] string Method,
    [property: Description("Series that chose it.")] int Series,
    [property: Description("Of those, series too short to choose that took their class's best.")] int ByClassFallback,
    [property: Description("Share of the class's series.")] decimal Share,
    [property: Description("Whether the method uses the ML model (fasttree, tsb_fasttree).")] bool UsesModel);

/// <summary>One method's backtest figures in the version's class, on the validation or the test origins.</summary>
public sealed record ModelBenchmark(
    [property: Description("Method: zero, naive, snaive, ma3, ses, croston, sba, tsb, fasttree or tsb_fasttree.")] string Method,
    [property: Description("validation (origins 1-6, where choices are made) or test (origins 7-8, reported only).")] string OriginSet,
    [property: Description("Series scored.")] int SeriesCount,
    [property: Description("Series-weighted mean RMSSE.")] decimal Rmsse,
    [property: Description("Series-weighted mean MASE.")] decimal Mase,
    [property: Description("Series-weighted scaled bias; positive over-forecasts.")] decimal? Bias);

/// <summary>A model version with its reproducibility record and backtest figures.</summary>
public sealed record ModelVersionDetails(
    [property: Description("The version.")] ModelVersionSummary Version,
    [property: Description("The hyperparameters and seed as JSON (ADR 0034, 15.1).")] string Hyperparameters,
    [property: Description("First week of the training window.")] DateOnly TrainingFrom,
    [property: Description("Last day before the test origins.")] DateOnly TrainingTo,
    [property: Description("First day of the test origins.")] DateOnly TestFrom,
    [property: Description("Last day of the test origins.")] DateOnly TestTo,
    [property: Description("Who pinned it, if pinned.")] Guid? PinnedBy,
    [property: Description("When it was pinned.")] DateTimeOffset? PinnedAt,
    [property: Description("Backtest figures of every method in the version's class.")] IReadOnlyList<ModelBenchmark> Benchmarks,
    [property: Description("The methods the class's series chose on validation, most chosen first (STAGE_8_PLAN 15.16).")] IReadOnlyList<ModelMethodChoice>? MethodChoices = null,
    [property: Description("The reproducibility record (STAGE_8_PLAN 15.7): commit, training-data hash and seed; null for a version trained before PR 8f2b2.")] ModelReproducibility? Reproducibility = null,
    [property: Description("Permutation feature importance on the validation rows of the version's class, most important first (15.3).")] IReadOnlyList<ModelFeatureImportance>? FeatureImportance = null,
    [property: Description("The promotion decision of the version's class: whether its served policy passed the gate (ADR 0034 amendment 6); null before the gate existed.")] bool? GatePassed = null);

/// <summary>The method one series of a version's class chose on validation (STAGE_8_PLAN 15.5: searchable on the model screen).</summary>
public sealed record ModelSeriesChoice(
    [property: Description("Hub code.")] string? Hub,
    [property: Description("Demand key of the series (the part, or the pooled group).")] long GroupId,
    [property: Description("OEM part number of the demand key.")] string? OemPartNumber,
    [property: Description("Demand class of the series.")] string DemandClass,
    [property: Description("The method the series chose on validation.")] string Method,
    [property: Description("Its best baseline, served while the class fails the gate.")] string? FallbackMethod,
    [property: Description("The series' validation RMSSE of its chosen method.")] decimal? ValidationRmsse);

/// <summary>What a model was trained from: the same commit, data hash and seed give the same model hash (STAGE_8_PLAN 15.7).</summary>
public sealed record ModelReproducibility(
    [property: Description("Git commit the training code was built from; null when the build had no git history.")] string? GitCommit,
    [property: Description("SHA-256 of the training snapshot: the ordered series, the window and the demand-key revision.")] string? DataSha256,
    [property: Description("Seed of the training.")] int? Seed);

/// <summary>One feature's permutation importance (STAGE_8_PLAN 15.3).</summary>
public sealed record ModelFeatureImportance(
    [property: Description("Feature as the model reads it; a categorical one is shuffled as a whole.")] string Feature,
    [property: Description("1 for the most important.")] int Rank,
    [property: Description("Mean rise of the validation RMSE in units when the feature is shuffled.")] decimal RmseIncrease,
    [property: Description("Standard deviation of the rise over the seeded permutations.")] decimal RmseIncreaseStd);

/// <summary>Pins or unpins a model version, with the user's reason (it goes into the audit trail).</summary>
public sealed record ModelPinChange([property: Description("The user's reason, 5 to 300 characters.")] string Reason);

public sealed class ModelPinChangeValidator : AbstractValidator<ModelPinChange>
{
    public ModelPinChangeValidator() =>
        RuleFor(c => c.Reason).NotEmpty().Must(r => r is not null && r.Trim().Length is >= 5 and <= 300)
            .WithMessage("The reason has 5 to 300 characters.");
}
