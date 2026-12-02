using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace SmartSpare.Modules.Forecasting.Infrastructure.Persistence;

/// <summary>
/// One non-trivial demand key as Forecasting copies it (PR 8c2a, ADR 0034 decision 1, ADR 0027 decision 5): the part's
/// demand counts for <see cref="CurrentPartId"/>, times <see cref="Factor"/>, in the series of <see cref="GroupId"/>. A part
/// without a row maps to itself. Written only through <c>forecast.apply_demand_keys</c>.
/// </summary>
internal sealed class DemandKeyCopy
{
    public long PartId { get; set; }

    public long CurrentPartId { get; set; }

    public long GroupId { get; set; }

    public decimal Factor { get; set; }
}

/// <summary>The revision of the demand-key set in the copy (one row); an event applies only with a newer revision.</summary>
internal sealed class DemandKeyRevision
{
    public short Id { get; set; }

    public long Revision { get; set; }

    public DateTimeOffset AppliedAt { get; set; }
}

/// <summary>
/// A catalogue part as Forecasting copies it (PR 8c2a, MODULE_MAPPING X17): the brand id for the brand scope of decisions,
/// the codes and description for the explanation. Written only through <c>forecast.apply_parts</c>, newest event wins.
/// </summary>
internal sealed class PartSnapshotCopy
{
    public long PartId { get; set; }

    public short? BrandId { get; set; }

    public string BrandCode { get; set; } = null!;

    public string OemPartNumber { get; set; } = null!;

    public string Description { get; set; } = null!;

    public string UnitOfMeasure { get; set; } = null!;

    public bool IsActive { get; set; }

    public DateTimeOffset SourceOccurredAt { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    public string? CategoryCode { get; set; }
}

/// <summary><c>forecast.demand_key_copy</c> (PR 8c2a), fed by Inventory's <c>PartDemandKeysChanged</c>; SQL in <c>db/sql/forecasting/0007_catalogue_copies.sql</c>.</summary>
internal sealed class DemandKeyCopyConfiguration : IEntityTypeConfiguration<DemandKeyCopy>
{
    public void Configure(EntityTypeBuilder<DemandKeyCopy> builder)
    {
        builder.ToTable("demand_key_copy", "forecast", t =>
        {
            t.HasComment("Read-only copy of the non-trivial rows of Inventory's catalog.v_part_demand_key (ADR 0027 decision 5, ADR 0034), fed by PartDemandKeysChanged; a part without a row maps to itself. Written only by forecast.apply_demand_keys.");
            t.HasCheckConstraint("ck_demand_key_copy_factor", "(factor > (0)::numeric)");
        });
        builder.HasKey(x => x.PartId).HasName("pk_demand_key_copy");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("Inventory part id; no cross-module FK.");
        builder.Property(x => x.CurrentPartId).HasColumnName("current_part_id").HasColumnOrder(1).HasColumnType("bigint").HasComment("End of the part's supersession chain.");
        builder.Property(x => x.GroupId).HasColumnName("group_id").HasColumnOrder(2).HasColumnType("bigint").HasComment("Interchangeability group of the current part (its smallest part id): the series the demand belongs to.");
        builder.Property(x => x.Factor).HasColumnName("factor").HasColumnOrder(3).HasColumnType("numeric").HasComment("Units of the current part per unit of the part's demand (product of the chain's scaling factors).");
        builder.HasIndex(x => x.GroupId).HasDatabaseName("ix_demand_key_copy_group");
    }
}

/// <summary><c>forecast.demand_key_revision</c> (PR 8c2a): the newest applied revision of the demand-key set.</summary>
internal sealed class DemandKeyRevisionConfiguration : IEntityTypeConfiguration<DemandKeyRevision>
{
    public void Configure(EntityTypeBuilder<DemandKeyRevision> builder)
    {
        builder.ToTable("demand_key_revision", "forecast", t =>
        {
            t.HasComment("Newest PartDemandKeysChanged revision applied (one row); an older or repeated event is ignored. Written only by forecast.apply_demand_keys.");
            t.HasCheckConstraint("ck_demand_key_revision_single", "(id = 1)");
        });
        builder.HasKey(x => x.Id).HasName("pk_demand_key_revision");
        builder.Property(x => x.Id).HasColumnName("id").HasColumnOrder(0).HasColumnType("smallint").ValueGeneratedNever().HasComment("Always 1.");
        builder.Property(x => x.Revision).HasColumnName("revision").HasColumnOrder(1).HasColumnType("bigint").HasComment("Revision of the applied set.");
        builder.Property(x => x.AppliedAt).HasColumnName("applied_at").HasColumnOrder(2).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the revision was applied.");
    }
}

/// <summary><c>forecast.part_snapshot</c> (PR 8c2a), fed by Inventory's <c>PartCatalogChanged</c>; SQL in <c>db/sql/forecasting/0007_catalogue_copies.sql</c>.</summary>
internal sealed class PartSnapshotCopyConfiguration : IEntityTypeConfiguration<PartSnapshotCopy>
{
    public void Configure(EntityTypeBuilder<PartSnapshotCopy> builder)
    {
        builder.ToTable("part_snapshot", "forecast", t =>
            t.HasComment("Read-only copy of Inventory's catalogue parts (MODULE_MAPPING X17, ADR 0034), fed by PartCatalogChanged, newest event per part wins; the brand id scopes decisions. Written only by forecast.apply_parts."));
        builder.HasKey(x => x.PartId).HasName("pk_part_snapshot");
        builder.Property(x => x.PartId).HasColumnName("part_id").HasColumnOrder(0).HasColumnType("bigint").ValueGeneratedNever().HasComment("Inventory part id; no cross-module FK.");
        builder.Property(x => x.BrandId).HasColumnName("brand_id").HasColumnOrder(1).HasColumnType("smallint").HasComment("Inventory brand id; NULL until an event that carries it arrives.");
        builder.Property(x => x.BrandCode).HasColumnName("brand_code").HasColumnOrder(2).HasColumnType("character varying(10)").HasComment("Brand code.");
        builder.Property(x => x.OemPartNumber).HasColumnName("oem_part_number").HasColumnOrder(3).HasColumnType("character varying(40)").HasComment("OEM part number.");
        builder.Property(x => x.Description).HasColumnName("description").HasColumnOrder(4).HasColumnType("character varying(300)").HasComment("Part description.");
        builder.Property(x => x.UnitOfMeasure).HasColumnName("unit_of_measure").HasColumnOrder(5).HasColumnType("character varying(10)").HasComment("Unit of measure code.");
        builder.Property(x => x.IsActive).HasColumnName("is_active").HasColumnOrder(6).HasColumnType("boolean").HasComment("False for an archived part.");
        builder.Property(x => x.SourceOccurredAt).HasColumnName("source_occurred_at").HasColumnOrder(7).HasColumnType("timestamp with time zone").HasComment("OccurredAt of the event the row came from; an older event is ignored.");
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").HasColumnOrder(8).HasColumnType("timestamp with time zone").HasDefaultValueSql("now()").HasComment("Time the row was last applied.");
        builder.Property(x => x.CategoryCode).HasColumnName("category_code").HasColumnOrder(9).HasColumnType("character varying(30)").HasComment("Part category code (a feature of the model, PR 8f2a); NULL until an event that carries it arrives.");
        builder.HasIndex(x => x.BrandId).HasDatabaseName("ix_part_snapshot_brand");
    }
}
