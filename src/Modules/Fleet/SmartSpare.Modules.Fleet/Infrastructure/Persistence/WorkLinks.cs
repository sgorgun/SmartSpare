namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence;

/// <summary>
/// A service work of a maintenance plan (<c>fleet.maintenance_plan_work</c>, STAGE_7_PLAN 4.3, PR 7m2). Plans are OEM
/// reference data maintained by migrations and the demo data, so the link is written by SQL only; the plan's kit is the
/// sum of its works' kits (the view <c>fleet.maintenance_plan_part</c>).
/// </summary>
internal sealed class MaintenancePlanWork
{
    public int MaintenancePlanId { get; set; }

    public int ServiceWorkId { get; set; }
}

/// <summary>
/// A service work of a service order with its norm hours at drafting time (<c>fleet.service_order_work</c>, PR 7m2), so
/// a later change of the work never changes an existing order. Written by <c>fleet.create_service_order_draft</c>.
/// </summary>
internal sealed class ServiceOrderWork
{
    public long ServiceOrderId { get; set; }

    public int ServiceWorkId { get; set; }

    public decimal NormHours { get; set; }
}
