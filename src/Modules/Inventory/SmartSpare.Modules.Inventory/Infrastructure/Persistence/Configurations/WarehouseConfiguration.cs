using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SmartSpare.Infrastructure.MasterData;
using SmartSpare.Modules.Inventory.Domain.Catalog;

namespace SmartSpare.Modules.Inventory.Infrastructure.Persistence.Configurations;

/// <summary>
/// <c>inventory.warehouse</c> on the shared master-data mechanism (PR 7j2, ADR 0025): the V016 columns, with the archive
/// columns in place of <c>is_active</c>. Triggers (audit, <c>updated_at</c>, the archive guard), the grants without
/// UPDATE on <c>code</c> and the view of archived hubs still in use: <c>db/sql/inventory/0027_warehouses_as_catalogue.sql</c>.
/// </summary>
internal sealed class WarehouseConfiguration : IEntityTypeConfiguration<Warehouse>
{
    public const string Table = "warehouse";

    public void Configure(EntityTypeBuilder<Warehouse> builder)
    {
        builder.ToTable(Table, "inventory", t =>
        {
            t.HasComment("Regional branch warehouses (Vilnius central hub, Kaunas, Klaipėda, Šiauliai, Panevėžys, Marijampolė, Utena).");
            t.HasCheckConstraint("ck_warehouse_code", "((code)::text ~ '^[A-Z]{3,10}$'::text)");
            t.HasCheckConstraint("ck_warehouse_lat", "((latitude >= ('-90'::integer)::numeric) AND (latitude <= (90)::numeric))");
            t.HasCheckConstraint("ck_warehouse_lon", "((longitude >= ('-180'::integer)::numeric) AND (longitude <= (180)::numeric))");
            t.HasArchiveCheck(Table);
        });

        builder.MapMasterRecord<Warehouse, short>(Table, 10, "KLP");
        builder.Property(x => x.Id).HasColumnType("smallint");
        builder.Property(x => x.Code).HasComment("Business key, e.g. KLP; fixed for everyone after creation (no UPDATE grant on the column).");
        builder.Property(x => x.Name).HasColumnType($"character varying({Warehouse.MaxNameLength})");
        builder.Property(x => x.City).HasColumnName("city").HasColumnOrder(3).HasColumnType($"character varying({Warehouse.MaxCityLength})");
        builder.Property(x => x.Address).HasColumnName("address").HasColumnOrder(4).HasColumnType($"character varying({Warehouse.MaxAddressLength})");
        builder.Property(x => x.IsCentralHub).HasColumnName("is_central_hub").HasColumnOrder(5).HasColumnType("boolean").HasDefaultValueSql("false").HasComment("Flag: central hub.").ValueGeneratedNever();
        builder.Property(x => x.Latitude).HasColumnName("latitude").HasColumnOrder(6).HasColumnType("numeric(8,5)");
        builder.Property(x => x.Longitude).HasColumnName("longitude").HasColumnOrder(7).HasColumnType("numeric(8,5)");

        builder.HasIndex(x => x.IsCentralHub).HasDatabaseName("uq_warehouse_single_central_hub").IsUnique().HasFilter("is_central_hub");
    }
}
