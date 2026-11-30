using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>The functions call <c>util.require_brand_scope</c> from the platform migration (ADR 0020).</summary>
[MigrationDependsOn("platform", "20261130135049_BrandScope")]
internal partial class BrandCopyAndScope;
