using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Migrations;

/// <summary>The trigger function comes from the platform migration (ADR 0020, #232).</summary>
[MigrationDependsOn("platform", "20261128223416_PlatformWritePermission")]
internal partial class CatalogueWritePermissions;
