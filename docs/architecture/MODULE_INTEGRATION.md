# SmartSpare — Module Integration (end of stage 7)

How the six modules depend on each other as built at the end of stage 7. Modules change each other's state only through integration events (Outbox → transport → Inbox, ADR 0003, ADR 0017); cross-module reads use event-fed, read-only copies (ADR 0029 amendment 2). The tables behind every arrow are listed in [MODULE_MAPPING.md](../database/MODULE_MAPPING.md) section 3.5; the deployment view is [diagrams/architecture.svg](diagrams/architecture.svg).

Each module runs as its own service, and the events travel between the services over RabbitMQ (one topic exchange per publishing module, one quorum queue per consumer). The local `SmartSpare.Host` delivers the same events in process.

## 1. Module context

An arrow points from the publisher to the consumer and is labelled with the events. Dashed arrows are planned for stage 8.

```mermaid
flowchart LR
    BFF["BFF<br/>(host or gateway)"]
    ID["Identity<br/>employees · positions · permissions<br/>accounts · sessions"]
    INV["Inventory<br/>catalogues · stock ledger<br/>transfers · kit holds · receipts posting"]
    FL["Fleet<br/>customers · machines · service works<br/>maintenance plans · service orders"]
    PR["Procurement<br/>suppliers · prices · purchase orders<br/>goods receipts"]
    FC["Forecasting<br/>models · forecasts · recommendations"]
    RP["Reporting<br/>marts · KPIs · data quality"]

    BFF -- "ICredentialVerifier<br/>IRolePermissions (sync)" --> ID
    ID -- "EmployeeDirectoryChanged" --> INV
    ID -- "EmployeeDirectoryChanged" --> FL
    ID -- "EmployeeDirectoryChanged" --> PR
    INV -- "BrandCatalogChanged · WarehouseCatalogChanged<br/>ResponsibilitiesChanged" --> ID
    INV -- "Part/Brand/WarehouseCatalogChanged<br/>ServiceKitReserved · Issued · ReservationExpired" --> FL
    INV -- "Part/Brand/WarehouseCatalogChanged" --> PR
    FL -- "ServiceOrderDrafted · LinesChanged · Completed · Cancelled<br/>ServiceKitReleaseRequested · HubReferencesChanged" --> INV
    PR -- "PurchaseOrderReleased · ReturnedToDraft · Cancelled<br/>GoodsReceiptPosted" --> INV
    PR -- "PrimarySupplierChanged · LeadTimeDefaultChanged" --> FC
    INV -- "DemandWeekChanged · PartDemandKeysChanged<br/>Part/WarehouseCatalogChanged · StockPositionsCaptured" --> FC
    FC -- "PlanningSnapshotRequested" --> INV
    FC -- "PlanningSnapshotRequested" --> FL
    FL -- "MaintenanceDemandCaptured" --> FC
    INV -- "TransferApproved · Rejected · Cancelled" --> FC
    FC -- "TransferRequested" --> INV
    FC -- "PurchaseRequested" --> PR
    PR -- "PurchaseRequestAnswered" --> FC
    RP -. "reads every schema (marts, the Reporting exception)" .-> INV
```

Reporting is the deliberate exception: its marts and views read the other schemas in the shared database (ARCHITECTURE_DECISIONS section 2). It never writes another schema.

## 1a. A recommendation decision (UC01 steps 10-11, US13, #14)

A planner decides a recommendation in Forecasting; Inventory or Procurement fulfils it, and the answer comes back as an event
(PR 8i, STAGE_8_PLAN 6). No module writes another's tables: `forecast.decide_recommendation`, which did, is gone.

```mermaid
sequenceDiagram
    autonumber
    actor Planner
    participant FC as Forecasting
    participant INV as Inventory
    participant PR as Procurement

    Planner->>FC: POST /recommendations/{id}/accept or /override (If-Match)
    FC->>FC: brand scope (API and record_recommendation_decision),<br/>status accepted + outbox, one transaction
    alt transfer
        FC-)INV: TransferRequested (acting user: the planner, attribution only)
        INV->>INV: fulfil_transfer_request: transfer with recommendation_id,<br/>firm reservation at the donor (US10)
        alt reserved
            INV-)FC: TransferApproved
            FC->>FC: recommendation names its transfer order
        else SS200 / SS201 (stock or safety buffer)
            INV-)FC: TransferRejected
            FC->>FC: back to open, the reason in its history
        end
    else purchase
        FC-)PR: PurchaseRequested
        PR->>PR: fulfil_purchase_request: line in the draft order<br/>of the supplier and hub (MOQ, pack, price)
        PR-)FC: PurchaseRequestAnswered (accepted with the order, or refused)
    end
    Note over FC: until the answer arrives: accepted, awaiting fulfilment
```

Purchases can also be accepted in batches of at most 100 (`POST /recommendations/accept-batch`, #657). The flow per item is the
same: every item commits its own decision and its own `PurchaseRequested`, one after the other, so no new event, queue or
subscription exists, and a refused item or a refusal by Procurement concerns that item only.

A transfer of a recommendation that is cancelled later in Inventory sends `TransferCancelled`, and the recommendation is open
again. Broker subscriptions after 8i: 43 of 45 (ADR 0017 §5).

## 2. Rights: from the organisation to the session

Rights have one source: the employee's position and their assignments (ADR 0026, ADR 0028). A position gives roles; a role gives permissions; brand scope and hub access come from being a responsible employee of a brand or a warehouse, which Inventory owns. Identity keeps a projection of those assignments and never accepts a right from anywhere else.

```mermaid
sequenceDiagram
    autonumber
    actor Admin as Administrator
    participant ID as Identity
    participant INV as Inventory
    participant BFF as BFF (session check)
    actor User as Employee's session

    Admin->>ID: Move the employee to another position
    ID->>ID: Roles from iam.position_role,<br/>rotate the security stamp (same transaction)
    Admin->>INV: Make the employee responsible for a brand or hub<br/>(/admin/responsibilities)
    INV->>INV: catalog.brand_responsible / inventory.warehouse_responsible<br/>+ outbox in the same transaction
    INV-)ID: ResponsibilitiesChanged (full set of the record)
    ID->>ID: iam.apply_responsibilities: newest event per record,<br/>projection iam.employee_responsibility, rotate the stamp
    loop every 30 s (session check interval)
        BFF->>ID: ICredentialVerifier: is the stamp still current?
    end
    ID-->>BFF: stamp changed
    BFF-->>User: session ends; the next sign-in carries<br/>the new roles, brands and hubs
    Note over ID,BFF: Leaving the company (deactivation) refuses sign-in at once<br/>and ends the open session within the interval
```

The session context then carries the result to the database: `SessionContextInterceptor` writes the user, roles, permissions, brands and hubs into transaction-local settings, and the SQL business functions check them again (`util.require_permission`, `util.require_brand_scope`, `util.require_hub`). E2E scenario A (STAGE_7_PLAN 14.17 item 6) runs this flow end to end.

## 3. Purchase order to goods receipt

Purchase orders and goods receipts are Procurement documents; the stock ledger is Inventory's. Events carry the order's full open state and its revision, so a consumer applies only newer state and events that arrive out of order never undo it (ADR 0031, STAGE_7_PLAN 14.14).

```mermaid
sequenceDiagram
    autonumber
    actor Buyer as Buyer (planner)
    actor BM as Brand manager
    actor Keeper as Warehouse keeper
    participant PR as Procurement
    participant INV as Inventory

    Buyer->>PR: Create a draft from the supplier's orderable parts, submit
    alt total at or below the approval threshold
        PR->>PR: released at once
    else above the threshold
        PR->>PR: awaiting approval (four-eyes: never the author)
        BM->>PR: Approve (brand scope over every line)
        PR->>PR: released
    end
    PR-)INV: PurchaseOrderReleased (revision, open lines)
    INV->>INV: inventory.expected_receipt: shown as in transit<br/>(refused for an archived hub: parked in v_refused_expected_receipt)
    Keeper->>PR: Post a goods receipt at the own hub (no over-receipt)
    PR->>PR: procurement.post_goods_receipt: final document,<br/>order partially received or received, revision + 1
    PR-)INV: GoodsReceiptPosted (lines, order state, revision)
    INV->>INV: inventory.post_goods_receipt: one RECEIPT_PO per line<br/>(key inventory.goods_receipt_posting), lower the expected receipt
    opt return to draft or cancel
        PR-)INV: PurchaseOrderReturnedToDraft / PurchaseOrderCancelled
        INV->>INV: remove the open quantities, keep a tombstone of a closed order
    end
```

A wrong receipt is corrected with a stock adjustment (reason `GOODS_RECEIPT_ERROR`); the open quantity is not restored. E2E scenario B runs this flow with three users at three widths.

## 4. Catalogue changes and copies

Every catalogue uses the generic master-data mechanism (ADR 0025): search, paging, If-Match, archive with guards, history and CSV import with a dry-run. A catalogue whose records other modules reference publishes the full new state of the record; each consumer keeps its own copy.

```mermaid
sequenceDiagram
    autonumber
    actor Planner as Planner or administrator
    participant INV as Inventory (owner of the catalogue)
    participant FL as Fleet
    participant PR as Procurement
    participant ID as Identity

    Planner->>INV: Import a CSV (dry-run preview, then apply)<br/>or edit a record (If-Match)
    INV->>INV: catalogue row + audit + outbox, one transaction
    par copies
        INV-)FL: WarehouseCatalogChanged (snapshot)
        INV-)PR: WarehouseCatalogChanged (snapshot)
        INV-)ID: WarehouseCatalogChanged (snapshot)
    end
    FL->>FL: fleet.apply_warehouses: newest event wins
    Planner->>INV: Archive the hub
    INV->>INV: inventory.warehouse_archive_reasons: stock, open transfers,<br/>kit holds, expected receipts, responsible employees,<br/>Fleet's hub references (copy from HubReferencesChanged)
    alt any reason
        INV-->>Planner: refused, with every reason
    else none
        INV-)FL: WarehouseCatalogChanged (archived)
        Note over FL,ID: Copies mark the record archived; pickers stop offering it
    end
```

Parts and brands follow the same shape (`PartCatalogChanged` to Fleet and Procurement, `BrandCatalogChanged` to Fleet, Procurement and Identity), and so do employees from Identity (`EmployeeDirectoryChanged`). When a consumer refuses an event whose fact already happened, the refusal is parked in its copy, shown in a view and counted in a gauge, and a newer event clears it (ADR 0029 amendment 4). E2E scenario C runs the warehouse flow above.
