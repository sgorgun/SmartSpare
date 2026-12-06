using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence.Migrations;

/// <summary>
/// Replaces <c>forecast.v_recommendation_explained</c> and drops <c>forecast.fn_stock_position</c>, which Reporting's
/// transitional migration creates (X15, X17): on a fresh database it must run after that one (ADR 0020 amendment).
/// </summary>
[MigrationDependsOn("reporting", "20261116230254_TransitionalCrossModuleObjects")]
internal partial class Recommendations;
