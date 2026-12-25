# SmartSpare — Requirements

Status: **stage 7** (1 December 2026). Every requirement here is traced to code and tests in [TRACEABILITY.md](TRACEABILITY.md); `TraceabilityTests` fails when a requirement is missing from the matrix or a code path or test it names no longer exists.

## Source

The requirements come from two sources:

1. **The business analysis** (BA): *System for Agricultural Machinery Maintenance Planning and Spare Parts Demand Forecasting Using Machine Learning*, diploma Business Analysis document, English main version (`BA_Gorgun_Sergei.docx`). The specification freeze is 30 October 2026 (BA section 2.3). The document itself is not kept in this repository.
2. **The stage 7 requirements** of [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) (section 13.1 exit criteria and sections 1–7), decided by the product owner on top of the BA (section 9 below).

**How the BA text is recorded.**
- The column "BA text" quotes the BA verbatim. Names of the fictional personas are left out.
- Where the BA states a requirement in more than one place, the section is named.
- Items that the BA defines without a number (localisation, compliance, constraints) get ids here: LOC-n, CMP-n, CON-n.

**Changed by.** A later decision changed some BA statements. They are kept verbatim, and the column "Changed by" names the ADR or plan decision; the matrix then traces what was built (STAGE_7_PLAN 14.19). An inconsistency inside the BA is stated, not resolved.

**Priority** is the BA's MoSCoW. **Stage** is the stage of the [work plan](../architecture/ARCHITECTURE_DECISIONS.md) (section 13) that builds it.

## 1. Business goals and KPIs (context)

The BA measures five business goals with five KPIs (section 2.1). They are evaluated on synthetic data, not traced as requirements; what each figure rests on and where it is tested is in [TRACEABILITY, section 6](TRACEABILITY.md#6-business-kpis-context):

| KPI | Goal | Target | Result |
|---|---|---|---|
| KPI-01 Unit fill rate | BG1 minimise avoidable stockouts | ≥ 92.0 % in the simulated peak season | **not met**, simulated: 82.38 % with EUR 5.41 M of stock; today's rules 74.99 % with EUR 5.70 M ([results](../ml/SIMULATION_RESULTS.md)) |
| KPI-02 Forecast accuracy | BG3 forecast accuracy and transparency | ≥ 10 % lower RMSSE than the best of five statistical benchmarks, "without lower fill rate" | **not met**: no demand class passes the 10 % gate ([ML_REPORT 3.2](../ml/ML_REPORT.md#32-the-gate-on-the-served-policy-adr-0034-amendment-6)); the simulated fill rate is 1.98 points lower than with the benchmark forecast |
| KPI-03 Planning lead time | BG4, BG5 couple maintenance and shorten planning | ≤ 15 minutes per seasonal planning run | live on the KPI dashboard, computing time only |
| KPI-04 Recommendation acceptance | BG3 decision transparency | ≥ 80.0 % accepted without manual override | live on the KPI dashboard, on demo data; decisions made one by one are also shown apart from purchases accepted in batches (#657) |
| KPI-05 Non-moving stock | BG2 working capital | ≤ 10.0 % of inventory value | simulated: 7.44 %, met only when the parts still sell at another hub; 26.43 %, **not met**, when whole parts stop at every hub ([results](../ml/SIMULATION_RESULTS.md)). The live figure on the KPI dashboard is separate and rests on demo data |

## 2. Use cases

UC01 and UC02 are specified in BA section 2.6. UC03–UC08 appear only on the UML use-case diagram (BA Appendix B, Figure B.8), with a title and actors and no written scenario; they are recorded as the diagram states them.

| Id | Title (BA) | Actors (BA) | BA text | Changed by |
|---|---|---|---|---|
| UC01 | Calculate Regional Demand Forecast and Execute Inter-Warehouse Stock Transfer | Primary: Category Brand Manager. Secondary: Central Inventory Planner, Local Warehouse Keeper, Background Scheduler (Quartz.NET) | Trigger: "Brand Manager initiates a seasonal planning run for an equipment product line, or Quartz.NET triggers scheduled weekly rebalancing evaluation." Main scenario (steps 3–11): the system aggregates "(a) deterministic parts demand from scheduled engine-hour maintenance, and (b) stochastic baseline demand"; ML.NET projects consumption for each of the 7 warehouses; "Net Position = Available Stock + In-Transit - (Planned Maintenance Demand + ML Forecast Demand + Safety Stock Buffer)"; the rebalancing algorithm finds a donor above its safety buffer; the system generates an explainable transfer proposal and displays the breakdown (NFR08); the Brand Manager approves; "System creates an active Transfer Order record (TR-2026-0842), decrements available stock at Klaipėda, increments reserved stock, and dispatches a notification to the Klaipėda warehouse dispatch queue." A1: no donor above its buffer → an explainable purchase-order draft rounded to the supplier MOQ (EP05). A2: the manager overrides the quantity; the donor buffer is re-validated and the justification logged. E1: a concurrent change of donor stock is detected (row versioning), the transfer is aborted and the rebalancing re-runs. | Accept and transfer as integration events (MODULE_MAPPING 3.4, #14) |
| UC02 | Log Agricultural Machinery Operating Hours and Draft Maintenance Kit Reservation | Primary: Field Service Engineer. Secondary: Local Warehouse Keeper, Central Inventory Planner | Main scenario: the engineer opens the machinery field card on the tablet (WF03) and enters the latest engine-hours; "System validates input: verifies new hours > previous hours and daily accumulation rate is within plausible boundaries (<= 24h/day)"; detects crossing of the manufacturer's maintenance threshold; retrieves the interval's BOM service package; queries the nearest regional depot's stock; "creates Service Order Draft (SO-2026-0412) with status 'Parts Soft-Reserved' and sets 7-day expiration lock"; "sends push notification to Panevėžys warehouse keeper for service kit staging". A1: "Entered hours (312h) cannot be less than previous recorded reading (440h)"; the form blocks submission. Postconditions include "Service kit spare parts placed in 'Soft Reserved' state at regional depot for 7 days." | Kit reservation as integration events (ARCHITECTURE_DECISIONS section 4, stage 6) |
| UC03 | Manage spare parts catalogue | Central Planner | (diagram only) | Inconsistency inside the BA: US03 names the Brand Manager for the same capability. The build makes it a permission granted per position (ADR 0026, ADR 0028) |
| UC04 | Inspect multi-depot stock matrix | Warehouse Keeper, Central Planner | (diagram only) | — |
| UC05 | Flag exceptional one-off demand | Central Planner | (diagram only) | — |
| UC06 | Draft consolidated supplier PO | Brand Manager, Central Planner | (diagram only) «extend» UC01, condition "no donor stock" | — |
| UC07 | Link analogue parts for new SKUs | Brand Manager | (diagram only) | Typed analogue links (ADR 0027) |
| UC08 | Inspect audit traceability ledger | Brand Manager | (diagram only) | Inconsistency inside the BA: US18 names the Project Sponsor. The build makes it a permission granted per position (ADR 0028) |

## 3. User stories

BA Appendix A.1 (statements and Given/When/Then acceptance criteria) and section 2.5 (epics). Each statement completes "As a ⟨role⟩".

| Id | Title | Role | Priority | BA text | Changed by |
|---|---|---|---|---|---|
| US01 | Machinery Fleet Registry (EP01) | Service Engineer | Must | "I want to register agricultural machinery profiles (VIN, model, brand, manufacture year, farm owner) so that the fleet inventory is centrally tracked across regional territories." AC: "Given authenticated Service Engineer, When submitting valid machine registration form with unique VIN, Then machine record is created in PostgreSQL and status is set to 'Active'. If VIN is duplicate, Then system rejects submission with validation error." | The farm owner is a named customer, masked: ADR 0033 |
| US02 | Service Schedule Definition (EP01) | Brand Manager | Must | "I want to define model-specific maintenance interval packages (e.g., 500 / 750 / 1,500 h, with condition-dependent variants) and associated required parts kits so that routine service requirements are standardized per OEM guidelines." AC: "Given authenticated Brand Manager, When binding a list of SKU IDs and quantities to a specific machinery model at interval X hours, Then system validates all SKUs exist in catalog and saves service kit profile." | Kits are built from service works (ADR 0025 amendment, plan 14.9) |
| US03 | Spare Parts Catalog Management (EP02) | Brand Manager | Must | "I want to manage the catalog of 20,000 spare part SKUs (OEM part number, description, category, weight, unit cost) so that inventory records are consistently maintained across the dealership." AC: "Given authenticated Brand Manager, When uploading SKU catalog CSV or updating individual part details, Then system verifies uniqueness of OEM part number and updates catalog registry within 2.0 seconds." | Role: see UC03. The 2.0 seconds were measured on 25 December 2026 for the change of a single part (p95 341 ms, met), not for the CSV upload (#308) |
| US04 | Multi-Warehouse Stock Overview (EP02) | Local Warehouse Keeper | Must | "I want to view real-time stock balances across all 7 regional warehouses (available, reserved, in-transit) so that regional inventory availability is immediately transparent." AC: "Given authenticated Warehouse Keeper or Planner, When searching for an SKU, Then system displays a 7-warehouse breakdown showing on-hand, reserved, and net available quantities with last-updated timestamps." | — |
| US05 | Operating Hours Logging (EP01) | Service Engineer | Must | "I want to log latest machinery engine-hours from field inspections or telematics reports so that upcoming maintenance needs are projected automatically before breakdown occurs." AC: "Given an active machinery profile with current hours H1, When the engineer logs new hours H2 > H1, Then the system updates the machine odometer, calculates the remaining hours to the next OEM service interval and drafts a service order when the interval is crossed or <= 50 h remain. If H2 < H1, Then the submission is blocked with a rollback error." | — |
| US06 | Automated Maintenance Order Drafting (EP01) | Service Engineer | Must | "I want to have the system generate maintenance service order drafts with pre-allocated parts kits so that technicians do not have to manually look up filter and gasket part numbers." AC: "Given a machine crossing service threshold, When maintenance draft is generated, Then system automatically queries defined service kit (US02), checks local warehouse stock, and places parts in 'Soft Reserved' status for 7 days." | — |
| US07 | ML Demand Forecasting Pipeline (EP03) | Central Inventory Planner | Must | "I want to run machine learning forecasting models over historical demand and agrotechnical calendar weeks so that future seasonal and intermittent spare parts consumption is accurately predicted." AC: "Given >= 24 months of historical demand, When ML forecasting job executes, Then ML.NET FastTree regressor predicts weekly demand per SKU for the next 4–12 weeks and calculates RMSSE against holdout data and the five statistical benchmarks." Card A.2 adds: promoted to active inference "only if its RMSSE is at least 10% lower than that of the best statistical benchmark for the SKU's demand class". | — |
| US08 | Exceptional Demand Flagging (EP03) | Central Inventory Planner | Should | "I want to manually or automatically flag one-off bulk export orders or extraordinary non-recurring sales so that unusual demand spikes do not corrupt regular seasonal forecasting models." AC: "Given a demand transaction record exceeding 3 standard deviations of mean SKU demand, When user toggles 'Exceptional Demand' flag, Then transaction is excluded from future ML training datasets and audit reason is recorded." | — |
| US09 | Explainable Prediction Breakdown (EP03) | Brand Manager | Must | "I want to inspect the mathematical and operational breakdown behind every forecast recommendation so that I can trust algorithmic suggestions and understand the underlying drivers." AC: "Given an active forecast recommendation card, When user clicks 'Explain Calculation', Then system displays visual decomposition: (a) base trend, (b) scheduled maintenance demand, (c) lead-time buffer, and (d) safety stock allowance." | — |
| US10 | Inter-Warehouse Transfer Recommendation (EP04) | Brand Manager | Must | "I want to receive automated suggestions for transferring stock from donor hubs to deficit hubs so that regional shortages are resolved rapidly using internal inventory without external procurement." AC: "Given a detected shortage at Warehouse A, When donor Warehouse B possesses available surplus > safety buffer, Then system proposes transfer with transit time (<= 24h) and transport cost, prioritizing lowest-cost route." | — |
| US11 | Transfer Order Execution & Dispatch (EP04) | Local Warehouse Keeper | Must | "I want to process and confirm inter-warehouse transfer orders (picking, dispatching, and receiving) so that in-transit inventory is accurately tracked between regional branches." AC: "Given an approved transfer order, When dispatch keeper clicks 'Confirm Dispatch', Then donor warehouse available stock is decremented and status becomes 'In Transit'. When receiving keeper clicks 'Confirm Receipt', stock is credited to recipient hub." | — |
| US12 | Supplier Constraints & Lead-Time Rules (EP05) | Central Inventory Planner | Should | "I want to configure supplier lead times, minimum order quantities (MOQ), and packaging increments per SKU so that replenishment recommendations comply with vendor commercial contracts." AC: "Given authenticated Planner, When updating supplier parameters (MOQ = 10, Lead Time = 21 days), Then system validates numeric ranges and applies parameters as hard constraints in subsequent purchase order calculations." | One primary supplier per part, lead times as copies: ADR 0030 |
| US13 | Automated Purchase Order Drafting (EP05) | Brand Manager | Should | "I want to have the system generate consolidated purchase order drafts when regional stock cannot be balanced internally so that procurement cycle time is reduced from days to minutes." AC: "Given an unfulfilled net deficit across all 7 hubs, When rebalancing cannot satisfy demand, Then system generates supplier PO draft rounded up to supplier MOQ, displaying expected arrival date and estimated purchase cost." | — |
| US14 | Purchase Order Approval Workflow (EP05) | Project Sponsor / Manager | Should | "I want to review, modify, approve, or reject generated purchase order drafts so that procurement expenditures remain strictly controlled by authorized management." AC: "Given an open PO draft exceeding €5,000, When Brand Manager reviews lines and clicks 'Approve', Then system transitions PO status to 'Approved / Ready for Export' and logs digital signature in audit ledger." | The €5,000 constant became a configurable approval threshold per currency, with release below it (STAGE_7_PLAN 14.12). Inconsistency inside the BA: the role is the Project Sponsor / Manager, the acceptance criterion names the Brand Manager. The build grants `Procurement.PurchaseOrder.Approve` per position (ADR 0028) |
| US15 | Analogue Part Linking for New SKUs (EP03) | Brand Manager | Should | "I want to link newly introduced machinery parts to historical predecessor or analogue SKUs with a scaling factor so that the system can forecast demand for new equipment models lacking historical data." AC: "Given a new SKU with zero sales history, When user links it to historical analogue SKU #A with scaling factor 1.0, Then ML forecasting engine inherits transformed demand patterns of SKU #A for initial 12 weeks." | Typed links, interchangeability groups and supersession chains: ADR 0027 |
| US16 | Emergency Direct Purchase Dispatch (EP05) | Brand Manager | Could | "I want to initiate an emergency direct supplier order bypassing regular rebalancing during harvest crisis so that critical combine harvesters are not kept idle waiting for regular weekly transfer cycles." AC: "Given an active critical harvest breakdown ticket, When Brand Manager selects 'Emergency OEM Order', Then system flags PO with 'Urgent Harvest Dispatch', bypassing weekly batch aggregation and generating instant supplier export." | — |
| US17 | Export & Reporting Engine (EP05) | Central Inventory Planner | Could | "I want to export inventory balances, forecast accuracy reports, and purchase orders to CSV, Excel, and PDF formats so that external suppliers, the logistics department, and auditors receive standard operational documents." AC: "Given any tabular view (Stock, PO, Transfers), When user clicks 'Export to Excel / PDF', Then system generates structured file containing all active table filters and columns within 1.5 seconds." | CSV first; JSON, Excel and PDF in #302 (STAGE_7_PLAN 14.19) |
| US18 | Audit Logging & Traceability Ledger (EP02) | Project Sponsor | Should | "I want to inspect an immutable audit log of all inventory transfers, manual forecast overrides, and PO approvals so that complete operational accountability is maintained across all 7 warehouse hubs." AC: "Given any state-changing transaction (Stock Move, Reservation, PO Approval), When action commits, Then system appends immutable record containing Timestamp, User ID, Action Type, Previous Value, New Value, and Reason." | Personal columns kept out of the audit trail (ADR 0025 amendment, ADR 0033) |
| W01 | IoT / CAN-bus Telemetry Streaming (EP01) | Service Engineer | Won't (R1.0) | "I want engine-hours to be streamed automatically from machine telematics so that manual logging becomes unnecessary." "Out of scope for Release 1.0 (Section 2.3)." | — |
| W02 | Direct EDI / API Ordering (EP05) | Central Inventory Planner | Won't (R1.0) | "I want approved purchase orders to be placed directly in OEM supplier portals so that no file export is needed." "Out of scope for Release 1.0 (Section 2.3)." | — |

## 4. Non-functional requirements

BA section 2.7 (ISO/IEC 25010).

| Id | Category | BA text (attribute and requirement; target; verification) | Changed by |
|---|---|---|---|
| NFR01 | Performance efficiency | "API Response Latency: 95th percentile response time for catalog searches, stock lookups, and maintenance updates across 20,000 SKUs." Target: "<= 2.0 seconds under 50 concurrent simulated users in Azure." Verification: "Automated k6 load-testing script executing synthetic HTTP traffic against Azure endpoint." | Not changed. Measured in Azure on 25 December 2026 and met: slowest p95 562 ms ([LOAD_TEST.md](../operations/LOAD_TEST.md)) |
| NFR02 | Performance efficiency | "ML Batch Inference Speed: Full multi-warehouse demand forecasting run across all 20,000 SKUs." Target: "<= 60 seconds total execution time on Azure B2s compute instance." Verification: "Automated benchmark profiling of ML.NET prediction pipeline during scheduled night batch." | — |
| NFR03 | Data integrity | "Transactional ACID Consistency: Multi-warehouse stock reservations and transfers must guarantee zero duplicate allocations or negative stock balances." Target: "Zero phantom inventory records; 100% atomic rollbacks on simulated mid-transfer network drop." Verification: "High-concurrency unit and integration tests executing concurrent MediatR commands in parallel." | Own command handlers instead of MediatR: ADR 0005 |
| NFR04 | Security and access | "Role-Based Access Control (RBAC): Enforce cryptographic authentication and operational authorization boundaries." Target: "100% compliance: JWT bearer tokens (<= 60 min lifetime), PBKDF2 password hashing (ASP.NET Core Identity), TLS 1.2+ in transit." Verification: "Automated OWASP ZAP security vulnerability scan and role authorization regression tests." | No token in the browser: an HttpOnly cookie, and a 2-minute ES256 internal token between the gateway and the services (ARCHITECTURE_DECISIONS section 14, ADR 0014, ADR 0016); permissions instead of role checks (ADR 0028) |
| NFR05 | Usability, responsive UI | "Adaptive Multi-Device Presentation: Full operational capability across desktop (1920x1080), tablet (768x1024), and smartphone screens." Target: "MudBlazor adaptive grid layout refactoring without horizontal scroll or clipped form buttons." Verification: "Playwright cross-browser visual regression testing across desktop, iPad, and Android viewports." | The E2E widths are 1280 × 800, 820 × 1180 and 390 × 844, one per person (STAGE_7_PLAN 14.17) |
| NFR06 | Maintainability, architecture | "Clean Architecture Modularity: Core domain business logic and forecasting algorithms must remain independent of UI and database drivers." Target: "Zero direct dependencies from Domain Core to EF Core, ASP.NET Core, or MudBlazor libraries." Verification: "Static code analysis using ArchUnitNET / SonarQube enforcing Clean Architecture layer constraints." | Enforced with NetArchTest architecture tests (ARCHITECTURE_DECISIONS section 11) |
| NFR07 | Cloud cost | "Resource Footprint Economy: Entire software system (backend, frontend, PostgreSQL, and background jobs) must operate within a minimal Azure budget." Target: "<= €35.00 monthly cloud expenditure on Microsoft Azure shared / flexible compute tiers." Verification: "Azure Cost Management monthly billing report and resource telemetry monitoring." | Container Apps instead of App Service, estimate about €22–23 a month (ADR 0009 amendment, ADR 0015) |
| NFR08 | Decision explainability | "Algorithmic Transparency: Every automated transfer and purchase order proposal must display decomposed constituent drivers." Target: "100% of proposals display: (a) base demand, (b) maintenance reserve, (c) lead-time buffer, (d) safety stock." Verification: "Manual usability inspection and automated UI rendering assertion on recommendation cards." | — |
| NFR09 | Reliability (availability) | "Service Availability: web application and API available for all user roles, especially during the sowing and harvest seasons (April-October)." Target: ">= 99.5% monthly uptime (06:00-22:00 EET); RTO <= 4 h, RPO <= 24 h via daily automated PostgreSQL backups." Verification: "Azure Monitor availability tests every 5 min; monthly uptime report; quarterly backup-restore drill." | Monitoring in Grafana Cloud instead of Azure Monitor (ADR 0018) |

## 5. Transition requirements

BA Appendix C.2.

| Id | BA text | Changed by |
|---|---|---|
| TR-01 | "Bulk extraction and schema validation of 20,000 active spare part SKUs from legacy ERP databases" | — |
| TR-02 | "Cleansing and ingestion of 24 months of historical demand logs across 7 regional hubs with ISO 8601 UTC timestamps" | — |
| TR-03 | "Ingestion of model-specific OEM maintenance packages (intervals in operating hours) and associated BOM part kits for primary machinery lines." | Kits built from service works (STAGE_7_PLAN 14.9) |

## 6. Localisation

BA Appendix C.3.

| Id | BA text | Changed by |
|---|---|---|
| LOC-1 | "Currency operates strictly in Euros (EUR, €), formatted with European standard delimiters (1 250,50 €)" | Prices and purchase orders carry an ISO 4217 currency, no exchange rates (ADR 0030) |
| LOC-2 | "User interface is delivered in English (en-US), with localized field technician labels in Lithuanian (lt-LT)" | — |
| LOC-3 | "All timestamps adhere strictly to UTC internally and are rendered in Europe/Vilnius local time zone (UTC+2 / UTC+3 DST)." | — |

## 7. Compliance

BA section 2.8.

| Id | Topic | BA text | Changed by |
|---|---|---|---|
| CMP-1 | Data privacy (GDPR) | "SmartSpare processes only personal data of dealership employees (name, corporate e-mail, role and audit-log entries of their actions)." … "Farm owners in machinery records are stored only as pseudonymised customer IDs. No behavioural or location tracking is performed; audit logs are retained for 180 days and then purged automatically; all data are hosted in an EU Azure region." | Named customers with masking: **ADR 0033**; supplier contact persons as personal data (ADR 0030 amendment) |
| CMP-2 | Machinery safety and OEM authority | "SmartSpare treats OEM maintenance manuals as authoritative. The machine learning engine predicts spare parts consumption only; it is explicitly prohibited from overriding, extending or altering manufacturer-mandated service and safety inspection intervals." | — |
| CMP-3 | Accessibility (WCAG 2.1 AA) | "minimum contrast ratio of 4.5:1 for body text, full keyboard navigation across MudBlazor tables and forms, explicit ARIA labels on all transfer action buttons, and colour-blind-safe status indicators (icons alongside red/amber/green)." | — |
| CMP-4 | Research data | "All validation experiments, demand histories and warehouse stock balances use procedurally generated synthetic datasets that reflect Baltic agricultural distribution characteristics" | — |
| CMP-5 | Software licences | "All components of the technology stack are open source with permissive licences (MIT, Apache 2.0, PostgreSQL License) that allow commercial use; MediatR is pinned to v12.x (Apache 2.0)." | MediatR is not used: own handlers (ADR 0005) |

## 8. Constraints

BA sections 2.3 (assumptions and constraints) and 2.4 (architecture concept).

| Id | BA text | Changed by |
|---|---|---|
| CON-1 | Technology stack: "Bounded to: ASP.NET Core 10, C#, Blazor WebAssembly, MudBlazor, EF Core, PostgreSQL, ML.NET, and Quartz.NET." | RabbitMQ (ADR 0017), YARP (ADR 0015) and the Grafana stack (ADR 0018) added for the production topology |
| CON-2 | Cloud (replaced, see Changed by): "Microsoft Azure provides standard App Services, Azure Database for PostgreSQL Flexible Server, and Blob Storage." Constraint: "no dedicated enterprise Kubernetes or premium GPU clusters; monolithic deployment tier." | Container Apps, one service per module behind a gateway (ADR 0009 amendment, ADR 0015) |
| CON-3 | Architecture: "a Modular Monolith following Clean Architecture and Domain-Driven Design principles" … "Business operations are structured using Command Query Responsibility Segregation (CQRS) mediated through MediatR." | The architecture decision was superseded by **ADR 0015** (24 November 2026): a gateway and six independently deployed services. Own handler abstractions instead of MediatR (ADR 0005) |
| CON-4 | Scale: "The system design reliably supports 7 regional warehouses, 20,000 spare part SKUs, and 50 concurrent internal users in Lithuania." | Not changed. Measured together on 25 December 2026 ([LOAD_TEST.md](../operations/LOAD_TEST.md)) |

## 9. Stage 7 requirements

Decided by the product owner on top of the BA ([STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md), exit criteria in section 13.1; decisions in section 14). They make the BA's roles, catalogues and purchase orders concrete.

| Id | Requirement | Plan, ADR |
|---|---|---|
| S7-R1 | No user exists without an employee. Roles, brand scope and hub access are derived only from positions and assignments and shown with their origin; no endpoint or screen edits rights directly. | 1.1–1.5, 13.1 item 1; ADR 0026 |
| S7-R2 | Hub scoping guards writes only; reads stay unscoped. | 13.1 item 1; ADR 0026 decision 5 |
| S7-R3 | A change of position, template or assignment, or a deactivation, takes effect within the 30-second session check; sign-in is refused at once for a deactivated employee. | 1.4, 13.1 item 2 |
| S7-R4 | Endpoints and SQL functions check permissions, never role names, and permission/SQL parity holds. Roles are data, with the Administrator role locked; separation of duties and no self-granting are enforced; every role or template change is audited. | 1.8, 13.1 item 3; ADR 0028 |
| S7-R5 | Employee anonymisation overwrites the personal data, ends the account and keeps ids and history; it refuses the acting administrator. | 7, 13.1 item 8 |
| S7-M1 | Every catalogue offers search (trigram), filters, paging, If-Match, archive with guards, history, a CSV template, dry-run import with the 5 % gate, and export. | 2, 13.1 item 4; ADR 0025 |
| S7-M2 | Each catalogue lives in its owning module and reaches other modules only by events; copies are event-fed and written only by SECURITY DEFINER apply functions. | 3, 13.1 item 4; ADR 0029 |
| S7-M3 | Every API guard has a database twin: archive reasons are one function for the API guard and the trigger, and every catalogue table checks the write permission in the database. | 2.4, 14.4 item 7 |
| S7-M4 | Part analogues enforce type, direction, uniqueness and acyclicity in the database; the group and successor views exist. | 3.3, 13.1 item 5; ADR 0027 |
| S7-M5 | Documents pick only active entries and refuse archived references. | 4.1, 13.1 item 6 |
| S7-M6 | Service works drive plan and order kits without changing the reservation flow. | 4.3, 13.1 item 6; ADR 0025 amendment |
| S7-P1 | Purchase orders are released by a configurable threshold, with four-eyes approval above it and brand scope. | 5.1, 13.1 item 7; 14.12 |
| S7-P2 | A goods receipt reaches Inventory as `RECEIPT_PO` through `GoodsReceiptPosted` in both topologies. | 5.2–5.3, 13.1 item 7; ADR 0031 |
| S7-P3 | Purchase-order events carry the order's full open state and revision; Inventory's expected receipts apply only newer state. | 5.3, 14.14; ADR 0031 |
| S7-P4 | Exporting a released purchase order produces the supplier's CSV of its lines (part numbers, quantities, prices, currency, expected date), without personal data. | 5.1, 14.19 item 4 |
| S7-Q1 | Grants and SQL tests for every new object; the schema diff and the SQL suite are green; OpenAPI is complete with examples and error codes. | 7, 13.1 item 8 |
| S7-Q2 | "Load demo data" fills every catalogue; the demo data loads on any date; the demo refresh rebuilds it with today as "today". | 7, 13.1 item 9; 14.18; ADR 0032 |
| S7-Q3 | Three E2E scenarios (rights, procurement, master data) pass, each actor at their own width, with a layout check of every screen they touch at 390, 820 and 1280 px. | 7, 13.1 item 9; 14.17 |
| S7-Q4 | Unit coverage of business logic is gated and reported in every PR (gate 71, at least 74 at the end of stage 7). | 12.3, 13.1 item 9 |
| S7-Q5 | The stage 8 inputs exist: the demand key of analogue groups and supersession chains, and Forecasting's copies of primary suppliers and lead times. | 8; ADR 0027, ADR 0030 |
