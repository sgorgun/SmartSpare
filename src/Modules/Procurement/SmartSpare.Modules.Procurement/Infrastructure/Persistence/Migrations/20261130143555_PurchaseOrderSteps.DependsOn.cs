using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>The module-local overview replaces the view the transitional Reporting migration creates (X14, ADR 0020).</summary>
[MigrationDependsOn("reporting", "20261116230254_TransitionalCrossModuleObjects")]
internal partial class PurchaseOrderSteps;
