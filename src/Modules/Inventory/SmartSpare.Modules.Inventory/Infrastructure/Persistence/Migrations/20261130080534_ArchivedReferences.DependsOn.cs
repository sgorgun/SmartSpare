using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations;

/// <summary>The triggers raise through <c>util.raise_archived_reference</c> from the platform migration (ADR 0020).</summary>
[MigrationDependsOn("platform", "20261130080530_ArchivedReference")]
internal partial class ArchivedReferences;
