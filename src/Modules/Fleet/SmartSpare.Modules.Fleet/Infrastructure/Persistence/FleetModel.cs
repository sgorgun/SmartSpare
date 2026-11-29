namespace SmartSpare.Modules.Fleet.Infrastructure.Persistence;

// Data without behaviour (ADR 0013 rule 3): the read-only copies of other modules' data. The aggregates and catalogue
// records (customers PR 7l1b, machine models PR 7l2a) live in Domain/.

/// <summary>
/// Row of <c>fleet.part_snapshot</c>: Fleet's read-only copy of an Inventory part (MODULE_MAPPING 2.3, STAGE_6_PLAN 5.2),
/// written only by the consumer of <c>PartCatalogChanged</c>. <see cref="SourceOccurredAt"/> is the time of the event
/// that wrote the row, so a redelivered or late event never overwrites newer data.
/// </summary>
/// <summary>Read-only copy of an Inventory brand (STAGE_7_PLAN 3.2), written only by the BrandCatalogChanged consumer.</summary>
internal sealed class BrandSnapshot
{
    public short BrandId { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public bool IsArchived { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

internal sealed class PartSnapshot
{
    public long PartId { get; set; }

    public string BrandCode { get; set; } = null!;

    public string OemPartNumber { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string UnitOfMeasure { get; set; } = null!;

    public bool IsActive { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>
/// Read-only copy of an Identity employee (ADR 0029 amendment 2), written only through <c>fleet.apply_employees</c>: the
/// names in a Fleet record's history. The display name is personal data; Identity's anonymisation sends the anonymised one.
/// </summary>
internal sealed class EmployeeSnapshot
{
    public Guid EmployeeId { get; set; }

    public string Code { get; set; } = null!;

    public string DisplayName { get; set; } = null!;

    public bool IsActive { get; set; }

    public Guid? AccountId { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}

/// <summary>Read-only copy of an Inventory warehouse (ADR 0029), written only through <c>fleet.apply_warehouses</c>.</summary>
internal sealed class WarehouseSnapshot
{
    public short WarehouseId { get; set; }

    public string Code { get; set; } = null!;

    public string Name { get; set; } = null!;

    public bool IsCentralHub { get; set; }

    public bool IsArchived { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }
}
