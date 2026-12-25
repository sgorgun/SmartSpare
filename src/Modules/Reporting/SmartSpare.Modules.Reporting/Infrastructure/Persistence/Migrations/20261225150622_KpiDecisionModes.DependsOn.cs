using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Reporting.Infrastructure.Persistence.Migrations;

/// <summary>The view reads <c>forecast.recommendation.decided_in_batch</c>, which Forecasting's <c>BatchAcceptance</c> adds (#657).</summary>
[MigrationDependsOn("forecasting", "20261225150539_BatchAcceptance")]
internal partial class KpiDecisionModes;
