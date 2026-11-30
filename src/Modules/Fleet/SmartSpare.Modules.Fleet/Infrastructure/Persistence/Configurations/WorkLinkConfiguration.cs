using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Modules.Fleet.Domain.Maintenance;
using SmartSpare.Modules.Fleet.Domain.ServiceOrders;

namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence.Configurations;

/// <summary><c>fleet.maintenance_plan_work</c> (PR 7m2, STAGE_7_PLAN 4.3 item 1): plan ↔ service work.</summary>
internal sealed class MaintenancePlanWorkConfiguration : IEntityTypeConfiguration<MaintenancePlanWork>
{
    public void Configure(EntityTypeBuilder<MaintenancePlanWork> builder)
    {
        builder.ToTable("maintenance_plan_work", "fleet", t => t.HasComment("The service works of a maintenance plan; the plan's kit is the sum of their kits (fleet.maintenance_plan_part)."));
        builder.HasKey(x => new { x.MaintenancePlanId, x.ServiceWorkId }).HasName("pk_maintenance_plan_work");
        builder.Property(x => x.MaintenancePlanId).HasColumnName("maintenance_plan_id").HasColumnOrder(0).HasColumnType("integer").HasComment("Reference to fleet.maintenance_plan.");
        builder.Property(x => x.ServiceWorkId).HasColumnName("service_work_id").HasColumnOrder(1).HasColumnType("integer").HasComment("Reference to fleet.service_work.");
        builder.HasOne<MaintenancePlan>().WithMany().HasForeignKey(x => x.MaintenancePlanId).HasConstraintName("fk_maintenance_plan_work_plan").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ServiceWork>().WithMany().HasForeignKey(x => x.ServiceWorkId).HasConstraintName("fk_maintenance_plan_work_work").OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(x => x.ServiceWorkId).HasDatabaseName("ix_maintenance_plan_work_work");
    }
}

/// <summary><c>fleet.service_order_work</c> (PR 7m2, STAGE_7_PLAN 4.3 item 3): the works of an order with their norm hours at drafting time.</summary>
internal sealed class ServiceOrderWorkConfiguration : IEntityTypeConfiguration<ServiceOrderWork>
{
    public void Configure(EntityTypeBuilder<ServiceOrderWork> builder)
    {
        builder.ToTable("service_order_work", "fleet", t =>
        {
            t.HasComment("The service works of a service order with their norm hours when it was drafted; a later change of the work never changes the order.");
            t.HasCheckConstraint("ck_service_order_work_norm_hours", "((norm_hours > (0)::numeric) AND (norm_hours <= 999.99))");
        });
        builder.HasKey(x => new { x.ServiceOrderId, x.ServiceWorkId }).HasName("pk_service_order_work");
        builder.Property(x => x.ServiceOrderId).HasColumnName("service_order_id").HasColumnOrder(0).HasColumnType("bigint").HasComment("Reference to fleet.service_order.");
        builder.Property(x => x.ServiceWorkId).HasColumnName("service_work_id").HasColumnOrder(1).HasColumnType("integer").HasComment("Reference to fleet.service_work.");
        builder.Property(x => x.NormHours).HasColumnName("norm_hours").HasColumnOrder(2).HasColumnType("numeric(5,2)").HasComment("Norm hours of the work when the order was drafted.");
        builder.HasOne<ServiceOrder>().WithMany().HasForeignKey(x => x.ServiceOrderId).HasConstraintName("fk_service_order_work_order").OnDelete(DeleteBehavior.Cascade);
        builder.HasOne<ServiceWork>().WithMany().HasForeignKey(x => x.ServiceWorkId).HasConstraintName("fk_service_order_work_work").OnDelete(DeleteBehavior.NoAction);
        builder.HasIndex(x => x.ServiceWorkId).HasDatabaseName("ix_service_order_work_work");
    }
}
