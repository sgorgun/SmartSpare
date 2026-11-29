using SmartSpare.SharedKernel;

namespace SmartSpare.Modules.Procurement.Contracts;

/// <summary>A part's primary supplier and its lead time, or none (ADR 0030 decision 4).</summary>
public sealed record PrimarySupplierSnapshot(long PartId, int? SupplierId, short? LeadTimeDays);

/// <summary>
/// The primary supplier of parts, or its lead time, changed (ADR 0030 decision 4, PR 7k3c2): a part supplier was offered as
/// primary, made primary, archived while primary, or the primary's lead time changed. One event carries every part a
/// write touched; <c>procurement.lead-time-publish</c> sends them all for the initial fill and as a repair tool.
/// Forecasting keeps <c>forecast.primary_supplier_copy</c> from it.
/// </summary>
public sealed record PrimarySupplierChanged(IReadOnlyList<PrimarySupplierSnapshot> Parts) : IntegrationEvent;

/// <summary>
/// The default lead time of <c>procurement.lead_time_policy</c> changed (ADR 0030 decision 4): the lead time of a part
/// without a primary supplier. One event, not one per part. Forecasting keeps <c>forecast.lead_time_default_copy</c>.
/// </summary>
public sealed record LeadTimeDefaultChanged(short DefaultLeadTimeDays) : IntegrationEvent;
