using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations;

/// <summary>Replaces the in-transit function and view that the transitional Reporting migration creates (X13, ADR 0020).</summary>
[MigrationDependsOn("reporting", "20261116230254_TransitionalCrossModuleObjects")]
internal partial class ExpectedReceipts;
