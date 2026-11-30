using Microsoft.EntityFrameworkCore;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>fleet.maintenance_plan_part</c>: a table until PR 7m2, now a view with the same name and columns that sums the kits of
/// the plan's service works (STAGE_7_PLAN 4.3 item 2). Read-only for EF; <c>db/sql/fleet/0021</c> creates it.
/// </summary>
internal sealed class MaintenancePlanPartConfiguration : IEntityTypeConfiguration<MaintenancePlanPart>
{
    public void Configure(EntityTypeBuilder<MaintenancePlanPart> builder)
    {
        builder.ToView("maintenance_plan_part", "fleet");

        builder.HasKey(x => new { x.MaintenancePlanId, x.PartId });

        builder.Property(x => x.MaintenancePlanId).HasColumnName("maintenance_plan_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Reference to fleet.maintenance_plan.");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("Reference to catalog.part.");
        builder.Property(x => x.Quantity).HasColumnName("quantity").HasColumnOrder(2).HasColumnType("numeric(12,3)").HasComment("Quantity of the part in the service kit.");
        // A view: no keys or FKs in the database; the Parts navigation of MaintenancePlan reads it.
    }
}
