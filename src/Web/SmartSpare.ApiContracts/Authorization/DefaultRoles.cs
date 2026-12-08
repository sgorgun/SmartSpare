namespace SmartSpare.ApiContracts.Authorization;

/// <summary>
/// The permissions of the seeded roles (ADR 0028). They reproduce exactly the rights the role policies gave before
/// stage 7 PR 7x1 (the mapping table is in STAGE_7_PLAN 1.8 and <c>DefaultRolesTests</c> proves it). The database seed
/// (<c>db/sql/identity/0011_permissions.sql</c>) holds the same bundles; a test fails if the two differ. Roles are data:
/// administrators change them later, so code reads the database, not this table, except to seed, to test and to reset a
/// seeded role to its shipped permissions ("Reset to default"). The golden access matrix tests these bundles as shipped.
/// </summary>
public static class DefaultRoles
{
    private static readonly string[] ReadEverything =
    [
        Permissions.Inventory.Part.View, Permissions.Inventory.Brand.View, Permissions.Inventory.Manufacturer.View, Permissions.Inventory.Warehouse.View,
        Permissions.Inventory.Stock.View, Permissions.Inventory.Transfer.View, Permissions.Inventory.AdjustmentReason.View,
        Permissions.Fleet.Machine.View, Permissions.Fleet.ServiceOrder.View,
        Permissions.Procurement.Supplier.View,
        Permissions.Fleet.Customer.View,   // PR 7l1b: names stay masked without Fleet.Customer.ViewPersonalData
        Permissions.Fleet.MachineModel.View,   // PR 7l2a
        Permissions.Fleet.ServiceWork.View,   // PR 7m1
        Permissions.Procurement.PurchaseOrder.View,   // PR 7o1a
    ];

    /// <summary>Fleet master data (STAGE_7_PLAN 3.5 and 14.5; customers PR 7l1b, machine models PR 7l2a, machines PR 7l2b, service works PR 7m1): service engineers and administrators.</summary>
    private static readonly string[] MaintainFleetData =
    [
        Permissions.Fleet.Customer.Create, Permissions.Fleet.Customer.Edit, Permissions.Fleet.Customer.Archive,
        Permissions.Fleet.Customer.ViewPersonalData,
        Permissions.Fleet.MachineModel.Create, Permissions.Fleet.MachineModel.Edit, Permissions.Fleet.MachineModel.Archive,   // PR 7l2a
        Permissions.Fleet.Machine.Create, Permissions.Fleet.Machine.Edit, Permissions.Fleet.Machine.Archive,   // PR 7l2b
        Permissions.Fleet.ServiceWork.Create, Permissions.Fleet.ServiceWork.Edit, Permissions.Fleet.ServiceWork.Archive,   // PR 7m1
    ];

    public static IReadOnlyDictionary<string, IReadOnlySet<string>> Bundles { get; } = new Dictionary<string, IReadOnlySet<string>>
    {
        [AppRoles.Administrator] = Set(
        [
            Permissions.Organisation.Employee.View, Permissions.Organisation.Employee.Create,
            Permissions.Organisation.Employee.Edit, Permissions.Organisation.Employee.Archive,
            Permissions.Organisation.Employee.Anonymise,
            Permissions.Organisation.Position.View, Permissions.Organisation.Position.Create,
            Permissions.Organisation.Position.Edit, Permissions.Organisation.Position.Archive,
            Permissions.Organisation.Account.View, Permissions.Organisation.Account.Create,
            Permissions.Organisation.Account.Edit,
            Permissions.Organisation.Role.View, Permissions.Organisation.Role.Edit,
            Permissions.Organisation.Scope.AllHubs,
            Permissions.Inventory.Transfer.CancelAnyBrand, Permissions.Procurement.PurchaseOrder.CancelAnyBrand,
            Permissions.Inventory.Brand.ManageAssignments, Permissions.Inventory.Warehouse.ManageAssignments,
            Permissions.Inventory.Transfer.Cancel,
            Permissions.Inventory.Sale.Record,   // 9e, #479
            Permissions.Inventory.Stock.Adjust, Permissions.Inventory.Transfer.Dispatch,
            Permissions.Inventory.Transfer.Receive, Permissions.Procurement.PurchaseOrder.Receive,
            Permissions.Fleet.EngineHours.Record, Permissions.Fleet.ServiceOrder.Start,
            Permissions.Fleet.ServiceOrder.Complete,
            Permissions.Fleet.ServiceOrder.Create, Permissions.Fleet.ServiceOrder.Edit,
            Permissions.Fleet.ServiceOrder.Cancel,
            Permissions.Procurement.PurchaseOrder.Cancel,
            Permissions.Audit.Log.View,
            Permissions.Inventory.Import.View, Permissions.Inventory.Import.Run,
            Permissions.Inventory.AdjustmentReason.Create, Permissions.Inventory.AdjustmentReason.Edit,
            Permissions.Inventory.AdjustmentReason.Archive,
            Permissions.Inventory.Brand.Create, Permissions.Inventory.Brand.Edit, Permissions.Inventory.Brand.Archive,
            Permissions.Inventory.Manufacturer.Create, Permissions.Inventory.Manufacturer.Edit, Permissions.Inventory.Manufacturer.Archive,
            Permissions.Inventory.Part.Create, Permissions.Inventory.Part.Edit, Permissions.Inventory.Part.Archive,
            Permissions.Inventory.Warehouse.Create, Permissions.Inventory.Warehouse.Edit, Permissions.Inventory.Warehouse.Archive,
            Permissions.Procurement.Supplier.Edit,   // stage 7 (PR 7x3): administrators only by default, ADR 0028
            Permissions.Procurement.Supplier.Create, Permissions.Procurement.Supplier.Archive,   // PR 7k2, ADR 0030 decision 6
            Permissions.Procurement.Supplier.ViewPersonalData,   // PR 7l1c, plan 14.7
            Permissions.Procurement.ApprovalThreshold.Edit,   // PR 7o1a, plan 14.12
            Permissions.Forecasting.Model.View, Permissions.Forecasting.Model.Manage,   // PR 8f1c, ADR 0034 amendment 4
            Permissions.Forecasting.Forecast.View, Permissions.Forecasting.Run.Start, Permissions.Forecasting.Policy.Edit,   // PR 8g2a
            Permissions.Reporting.Kpi.View,   // PR 9b
            Permissions.Forecasting.Prediction.Try,   // PR 8g2d
            .. MaintainFleetData, Permissions.Fleet.Customer.Anonymise,   // PR 7l1b, plan 14.5
        ]),
        [AppRoles.BrandManager] = Set(
        [
            Permissions.Inventory.Stock.EditLevels, Permissions.Inventory.Demand.Flag,
            Permissions.Inventory.Transfer.Create, Permissions.Procurement.PurchaseOrder.Create,
            Permissions.Inventory.Transfer.Approve, Permissions.Inventory.Transfer.Cancel,
            Permissions.Fleet.ServiceOrder.Create, Permissions.Fleet.ServiceOrder.Edit,
            Permissions.Fleet.ServiceOrder.Cancel,
            Permissions.Procurement.PurchaseOrder.Approve, Permissions.Procurement.PurchaseOrder.Cancel,
            Permissions.Forecasting.Recommendation.Decide,
            Permissions.Procurement.Supplier.ViewPersonalData,   // PR 7l1c: buyers contact suppliers (plan 14.7)
            Permissions.Forecasting.Model.View,   // PR 8f1c
            Permissions.Forecasting.Forecast.View,   // PR 8g2a
            Permissions.Reporting.Kpi.View,   // PR 9b
        ]),
        [AppRoles.InventoryPlanner] = Set(
        [
            Permissions.Inventory.Transfer.ApproveAnyBrand, Permissions.Inventory.Transfer.CancelAnyBrand,
            Permissions.Forecasting.Recommendation.DecideAnyBrand,
            Permissions.Inventory.Stock.EditLevels, Permissions.Inventory.Demand.Flag,
            Permissions.Inventory.Transfer.Create, Permissions.Procurement.PurchaseOrder.Create,
            Permissions.Inventory.Transfer.Approve, Permissions.Inventory.Transfer.Cancel,
            Permissions.Forecasting.Recommendation.Decide,
            Permissions.Inventory.Import.View, Permissions.Inventory.Import.Run,
            Permissions.Inventory.AdjustmentReason.Create, Permissions.Inventory.AdjustmentReason.Edit,
            Permissions.Inventory.AdjustmentReason.Archive,
            Permissions.Inventory.Brand.Create, Permissions.Inventory.Brand.Edit, Permissions.Inventory.Brand.Archive,
            Permissions.Inventory.Manufacturer.Create, Permissions.Inventory.Manufacturer.Edit, Permissions.Inventory.Manufacturer.Archive,
            Permissions.Inventory.Part.Create, Permissions.Inventory.Part.Edit, Permissions.Inventory.Part.Archive,
            Permissions.Inventory.Warehouse.Create, Permissions.Inventory.Warehouse.Edit, Permissions.Inventory.Warehouse.Archive,
            Permissions.Procurement.Supplier.ViewPersonalData,   // PR 7l1c: buyers contact suppliers (plan 14.7)
            Permissions.Forecasting.Model.View, Permissions.Forecasting.Model.Manage,   // PR 8f1c: planners run forecasting
            Permissions.Forecasting.Forecast.View, Permissions.Forecasting.Run.Start,   // PR 8g2a
            Permissions.Reporting.Kpi.View,   // PR 9b
            Permissions.Forecasting.Prediction.Try,   // PR 8g2d
        ]),
        [AppRoles.WarehouseKeeper] = Set(
        [
            Permissions.Inventory.Sale.Record,   // 9e, #479
            Permissions.Inventory.Stock.Adjust, Permissions.Inventory.Transfer.Dispatch,
            Permissions.Inventory.Transfer.Receive, Permissions.Procurement.PurchaseOrder.Receive,
        ]),
        [AppRoles.ServiceEngineer] = Set(
        [
            Permissions.Fleet.EngineHours.Record, Permissions.Fleet.ServiceOrder.Start,
            Permissions.Fleet.ServiceOrder.Complete,
            Permissions.Fleet.ServiceOrder.Create, Permissions.Fleet.ServiceOrder.Edit,
            Permissions.Fleet.ServiceOrder.Cancel,
            .. MaintainFleetData,   // PR 7l1b, plan 14.5
        ]),
        [AppRoles.Sponsor] = Set(
        [
            Permissions.Procurement.PurchaseOrder.ApproveAnyBrand, Permissions.Procurement.PurchaseOrder.CancelAnyBrand,
            Permissions.Procurement.PurchaseOrder.Approve, Permissions.Procurement.PurchaseOrder.Cancel,
            Permissions.Audit.Log.View,
            Permissions.Forecasting.Model.View,   // PR 8f1c
            Permissions.Forecasting.Forecast.View,   // PR 8g2a
            Permissions.Reporting.Kpi.View,   // PR 9b
        ]),
    };

    /// <summary>The union of the default permissions of <paramref name="roles"/> (for tests and the seed check).</summary>
    public static IReadOnlySet<string> Of(IEnumerable<string> roles) =>
        roles.Where(Bundles.ContainsKey).SelectMany(r => Bundles[r]).ToHashSet(StringComparer.Ordinal);

    private static HashSet<string> Set(string[] permissions) => [.. permissions.Concat(ReadEverything)];
}
