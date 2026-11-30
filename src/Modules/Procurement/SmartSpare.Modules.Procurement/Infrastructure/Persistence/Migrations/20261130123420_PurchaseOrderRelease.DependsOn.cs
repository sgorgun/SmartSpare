using SmartSpare.Infrastructure.Persistence;

namespace SmartSpare.Modules.Procurement.Infrastructure.Persistence.Migrations;

/// <summary>The guards raise through <c>util.raise_archived_reference</c> from the platform migration (ADR 0020).</summary>
[MigrationDependsOn("platform", "20261130080530_ArchivedReference")]
internal partial class PurchaseOrderRelease;
