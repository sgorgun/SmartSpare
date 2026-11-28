using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>The currency foreign keys need Platform's ref.currency (ADR 0030, PR 7k1).</summary>
[MigrationDependsOn("platform", "20261128211843_Currencies")]
internal partial class PriceHistory;
