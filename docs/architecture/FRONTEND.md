# SmartSpare — Front-end

The web client of SmartSpare: what it is built with and why, how it is structured, how the main user flows work, and how
it is tested. Decisions: [ADR 0006](../adr/0006-frontend-blazor-wasm-mudblazor-bff.md) (Blazor WebAssembly, MudBlazor,
BFF) and [ADR 0014](../adr/0014-browser-sign-in-through-bff-endpoints.md) (sign-in through BFF endpoints). Status as of
stage 6: the shell, sign-in, role-based navigation and error handling, the Inventory screens (stage 5) and the Fleet
screens for the service engineer's tablet (stage 6) are done. Procurement, Forecasting and Reporting come with their
modules in stages 7–9.

## 1. Stack and why

| Choice | Why | Decision |
|---|---|---|
| **Blazor WebAssembly** (.NET 10, Blazor Web App template with global InteractiveWebAssembly and prerendering) | One language and one toolchain with the back-end. DTOs and validators are shared with the server through `SmartSpare.ApiContracts`. The UI runs in the browser, so no server state and no SignalR circuit, which keeps the services stateless and scalable to zero | [ADR 0006](../adr/0006-frontend-blazor-wasm-mudblazor-bff.md) |
| **MudBlazor 9** | Material components for a data-heavy admin UI (tables, forms, dialogs, snackbars), MIT, supports .NET 10 | [ADR 0006](../adr/0006-frontend-blazor-wasm-mudblazor-bff.md) |
| **BFF with an HttpOnly cookie** | No token ever reaches the browser, so an XSS can't steal one. The gateway (production) or the local `SmartSpare.Host` (development) owns the cookie and calls the services | [ADR 0014](../adr/0014-browser-sign-in-through-bff-endpoints.md), [ADR 0016](../adr/0016-authentication-behind-the-gateway.md) |
| **Strict CSP** | `script-src 'self' 'wasm-unsafe-eval'` plus the hash of the inline import map; no `unsafe-inline` scripts. `style-src` allows inline styles because MudBlazor computes them (accepted in ADR 0014) | `SecurityHeaders` in [`WebClientHosting.cs`](../../src/BuildingBlocks/SmartSpare.Bff/WebClientHosting.cs) |

Rejected, with reasons in ADR 0006: Fluent UI Blazor (fewer data components), Telerik, DevExpress and Syncfusion (paid),
and InteractiveServer and Auto render modes (server state and SignalR hinder scaling and splitting into services).

## 2. Component structure

The client is split into projects by when they load (code splitting, [ADR 0037](../adr/0037-lazy-loaded-areas-and-the-web-worker.md),
section 9). No project references a module: the shell and the shared library reference only `SmartSpare.ApiContracts`,
an area only the shared library (architecture tests `WebClient_ReferencesOnlyApiContracts`,
`Web_libraries_reference_only_the_contract_or_the_shared_library`). Every project keeps the client's namespaces
(`SmartSpare.Web.Client.Features.<Area>`), so the folders below are the same in whichever project holds them.

| Project | Loads | Holds |
|---|---|---|
| [`SmartSpare.Web.Client`](../../src/Web/SmartSpare.Web.Client) | at start | the shell: `Routes.razor` (with the lazy loading), `Program.cs`, `ClientServices.cs`, `Layout/`, `Features/Home`, sign-in, the user menu and the password page, `Shared/NotFound` and `RedirectToLogin` |
| [`SmartSpare.Web.Shared`](../../src/Web/SmartSpare.Web.Shared) | at start | `Http/` (handlers, problem messages), `Resources/` (the texts), the typed API clients of every area (registered at start), `Features/MasterData` (the catalogue components every area uses), `Shared/StatusChip`, `FleetTabs`, `LazyAreas` (the route → area map) |
| [`SmartSpare.Web.Inventory`](../../src/Web/SmartSpare.Web.Inventory) | on `/inventory…` | `Features/Inventory` |
| [`SmartSpare.Web.Fleet`](../../src/Web/SmartSpare.Web.Fleet) | on `/fleet…` | `Features/Fleet` |
| [`SmartSpare.Web.Procurement`](../../src/Web/SmartSpare.Web.Procurement) | on `/procurement…` | `Features/Procurement` |
| [`SmartSpare.Web.Forecasting`](../../src/Web/SmartSpare.Web.Forecasting) | on `/forecasting…` | `Features/Forecasting` |
| [`SmartSpare.Web.Reporting`](../../src/Web/SmartSpare.Web.Reporting) | on `/reporting` | the KPI dashboard |
| [`SmartSpare.Web.Audit`](../../src/Web/SmartSpare.Web.Audit) | on `/reporting/audit` | the audit ledger |
| [`SmartSpare.Web.Organisation`](../../src/Web/SmartSpare.Web.Organisation) | on `/admin…` | employees, positions, roles, users, responsibilities |

```
SmartSpare.Web.Client/
  Routes.razor              router: AuthorizeRouteView, redirect of anonymous users, "not authorized" message
  Program.cs, ClientServices.cs   services: MudBlazor, localization, policies, typed API clients with their handlers
  Layout/
    MainLayout.razor        app bar (menu button, title, user menu), responsive drawer, content container
    LoginLayout.razor       narrow centred layout of the sign-in page
    NavMenu.razor           the menu: areas the user's policies allow (NavigationAreas)
    NavigationAreas.cs      areas, their icons and the policies that show them
    SmartSpareTheme.cs      colours and typography (WCAG 2.1 AA contrast)
  Features/                 one folder per module, like the back-end
    Home/Home.razor         welcome and a card per visible area
    Identity/               Login.razor + LoginForm.cs, UserMenu.razor (sign-out, change password), UsersPage.razor (user
                            administration), ChangePasswordPage.razor, IdentityClient.cs
    Inventory/              InventoryTabs.razor (Parts, Stock, Transfers, Import by policy); InventoryPage.razor (parts
                            catalogue); StockPage.razor, StockPositionPage.razor (with the counter sale form for
                            Inventory.Sale.Record, PR 9e); TransfersPage.razor,
                            TransferDetailPage.razor, NewTransferPage.razor; ImportsPage.razor; status chips;
                            InventoryClient.cs
    Fleet/                  FleetTabs.razor (Machines, Due maintenance, Service orders, Customers, Machine
                            models, Service works); ServiceWorksPage.razor (norm hours with the review mark,
                            scope, standard kit editor); CustomersPage.razor and MachineModelsPage.razor on the shared catalogue
                            components (masked names as the API returns them, anonymise); FleetNames.cs (brand
                            and hub names by id); MachinesPage.razor (display name, inactive and
                            decommissioned badges, status filter, register), MachineEditor.razor (register and
                            change; VIN, name and hours read-only), MachineStatusChip.razor,
                            MachinePage.razor (the machine card, WF03: edit, decommission or restore, history)
                            with EngineHoursEntry.razor;
                            DueMaintenancePage.razor; ServiceOrdersPage.razor, ServiceOrderPage.razor,
                            NewServiceOrderPage.razor; due, order and kit status chips; EngineHoursInput.cs and
                            KitRefresh.cs (pure rules); FleetClient.cs
    Procurement/            ProcurementTabs.razor (Overview, Purchase orders, Suppliers); SuppliersPage.razor with
                            SupplierContactsPanel.razor (contacts masked as the API returns them; no form without
                            the personal-data permission), SupplierPartsPanel.razor, SupplierPricesPanel.razor;
                            LeadTimePolicyCard.razor, ApprovalThresholdsCard.razor (read by everyone, changed with
                            If-Match by holders of the permission); PurchaseOrdersPage.razor (status tabs, supplier
                            and hub filters, urgent chip), PurchaseOrderPage.razor (allowedActions, release note,
                            four-eyes and brand-scope sentence, price changes, draft lines, timeline, history),
                            NewPurchaseOrderPage.razor, OrderLinesEditor.razor + OrderLineRow.cs (part picker from
                            orderable-parts, new lines at the supplier's minimum, terms shown),
                            PurchaseOrderStatusChip.razor; GoodsReceiptsPage.razor, GoodsReceiptPage.razor (final,
                            no action), NewGoodsReceiptPage.razor (phone first: the keeper's hubs first, open lines
                            from receivable-lines, each capped at its open quantity, sticky post button) with
                            ReceiptLineRow.cs (pure receipt rules); ProcurementClient.cs
    Forecasting/            ForecastingPage.razor (runs with phase timings, Run now, models per class, planning
                            policy), RecommendationsPage.razor (cards with DriverBar.razor (a)-(d) in numbers and words,
                            RecommendationExplanationPanel.razor, accept / override with reason / reject, awaiting
                            fulfilment), ModelsPage.razor (versions, evaluation per method, the ethical-use note, "Try a series"),
                            SeriesPage.razor (history, forecast and band as a chart with the table beside it),
                            ForecastingTabs.razor; ForecastingClient.cs (stage 8, PR 8j)
    Reporting/              ReportingPage.razor (the KPI dashboard: KPI-01 to KPI-05 as cards with figure, target,
                            status as icon and words, what the status must be read with as text ("Demo data",
                            "Computing time only", "Simulated", #649), the simulated
                            results in a block of their own (#645), basis, as-of time and breakdown; menu only with Reporting.Kpi.View);
                            AuditLedgerScreen.razor (the audit ledger: filters by table, record, login, operation and
                            dates, newest first, initials for the actor, each changed column from old to new, "Older
                            entries" along the cursor; menu only with Audit.Log.View, PR 9d); ReportingClient.cs (stage 9)
  Shared/                   reusable components
    StatusChip.razor        a status as icon + text, never colour alone
    RedirectToLogin.razor   full navigation to /login?returnUrl=...
    NotFound.razor
  Http/                     the API layer
    ApiResult.cs            ApiResult<T> and ProblemInfo: a response is a value or a ProblemDetails, never an exception
    Handlers.cs             AntiforgeryHandler, UnauthorizedHandler, LoginLinks (safe return URLs)
    ProblemMessages.cs      ProblemDetails code → readable, localized message with "Reference: <trace id>"
  Resources/SharedResource.resx   every UI string (IStringLocalizer)
```

**API services.** Each module gets one typed client, `<Module>Client`, which calls only relative URLs. Today there are
two:
- `IdentityClient` for `/bff/login`, `/bff/logout`, `/bff/me`, `/api/v1/identity/users/...`, `/positions`, `/employees` and `/api/v1/identity/me/password`;
- `InventoryClient` for `/api/v1/inventory/parts`, `/warehouses`, `/stock`, `/stock-adjustments`, `/transfers` and `/imports`.

The clients share one handler chain, built per DI scope in `ClientServices.CreateHttpClient`:

```mermaid
flowchart LR
  C["IdentityClient, InventoryClient<br/>(one client per module)"] --> A["AntiforgeryHandler<br/>adds X-XSRF-TOKEN to POST/PUT/PATCH/DELETE"]
  A --> U["UnauthorizedHandler<br/>401 → reload to sign-in<br/>403 → snackbar with reference"]
  U --> H["HttpClientHandler<br/>same origin, the cookie goes along"]
  H --> B["BFF: gateway or local SmartSpare.Host"]
```

**State.** Plain scoped services and the cascading `AuthenticationState`; no Fluxor or Redux (ARCHITECTURE_DECISIONS §6).
The server prerenders the page and hands the browser an allow-listed principal: user id, name, roles, brands and
warehouse, never the security stamp (`ClientAuthenticationState`).

## 3. User flows

### 3.1 Sign-in

```mermaid
sequenceDiagram
  actor U as User
  participant B as Browser (Blazor WASM)
  participant F as BFF (gateway / host)
  participant I as Identity (service or module)
  U->>B: open any page
  B->>F: GET /inventory (no cookie)
  F-->>B: prerendered page, anonymous
  B->>B: RedirectToLogin → /login?returnUrl=%2Finventory
  B->>F: GET /bff/antiforgery
  F-->>B: request token (bound to the anonymous user)
  U->>B: user name, password, Sign in
  B->>B: validate with LoginRequestValidator (shared with the server)
  B->>F: POST /bff/login + X-XSRF-TOKEN
  F->>I: check credentials (HTTP with the gateway's service token, or in process)
  I-->>F: claims
  F-->>B: 204 + Set-Cookie __Host-SmartSpare (HttpOnly, Secure, SameSite=Strict)
  B->>F: full reload of /inventory (only local return URLs are followed)
  F-->>B: prerendered for the signed-in user, new antiforgery token
```

### 3.2 Wrong password, with a reference

```mermaid
sequenceDiagram
  actor U as User
  participant B as Browser
  participant F as BFF
  U->>B: wrong password, Sign in
  B->>F: POST /bff/login
  F-->>B: 400 ProblemDetails { code: SS-AUTH-001, traceId }
  B->>B: ProblemMessages: "The user name or password is incorrect. Reference: 4bf9…0e47"
  B-->>U: error alert under the form (role=alert)
  Note over U,F: Every failure (unknown user, wrong password, locked, inactive) gives the same message.<br/>The reference is the W3C trace id; operations find the request with it (TRACING.md).
```

### 3.3 Role-based navigation

```mermaid
flowchart TD
  S["Signed-in principal<br/>(roles, brands, warehouse)"] --> N["NavigationAccess.VisibleAsync"]
  N -->|for each area| P{"user passes any of<br/>the area's policies?"}
  P -->|yes| M["shown in the menu and as a card on Home"]
  P -->|no| H["hidden"]
  M --> R["route guarded by AuthorizeRouteView"]
  R --> E["every API endpoint checks its own policy on the server:<br/>the menu is convenience, not security"]
```

The policies come from `SmartSpare.ApiContracts` (`AppPolicies`), the same definitions the server enforces. Inventory
and Fleet are shown by their read policies, `ReadInventory` and `ReadFleet`, which every role has. The other areas
are shown by their action policies until their read policies arrive with stages 7–9. The bUnit test
`The_menu_shows_the_areas_the_roles_may_work_in` checks every role.

### 3.4 Session expiry and 401

```mermaid
sequenceDiagram
  participant B as Browser
  participant F as BFF
  participant I as Identity
  Note over F: every 5 minutes the cookie is re-validated
  B->>F: GET /api/v1/... (cookie)
  F->>I: session check (security stamp)
  I-->>F: revoked (password changed, user deactivated or anonymised)
  F-->>B: 401 ProblemDetails (cookie removed)
  B->>B: UnauthorizedHandler → full reload of /login?returnUrl=<current page>
  Note over B: after sign-in the user returns to the same page.<br/>A changed role re-issues the cookie with the new claims instead.
```

A 403 keeps the user on the page and shows "You are not allowed to do this." with the reference in a snackbar.

### 3.5 Sign-out

```mermaid
sequenceDiagram
  actor U as User
  participant B as Browser
  participant F as BFF
  U->>B: user menu → Sign out
  B->>F: POST /bff/logout + X-XSRF-TOKEN
  F-->>B: 204, cookie deleted
  B->>B: full reload of /login
  Note over B: the prerendered page is anonymous again;<br/>GET /bff/me answers isAuthenticated: false
```

### 3.6 Browsing the parts catalogue

```mermaid
sequenceDiagram
  participant U as User
  participant P as InventoryPage (MudDataGrid)
  participant C as InventoryClient
  participant F as BFF
  participant S as Inventory API
  U->>P: opens Inventory
  P->>C: ServerData(page 0, 25 rows)
  C->>F: GET /api/v1/inventory/parts?page=1&pageSize=25 (cookie)
  F->>S: same request, internal token (policy ReadInventory)
  S-->>P: { items, page, pageSize, totalCount }
  P-->>U: 25 rows and "1-25 of N"
  U->>P: types "cp-4821" (debounced 400 ms)
  P->>C: back to the first page, search=cp-4821
  C->>F: GET ...?page=1&pageSize=25&search=cp-4821
  F-->>P: 1 match
  Note over P: An error leaves the grid empty with "The parts could not be loaded."<br/>and an alert with the message and Reference: trace id.<br/>401 and 403 go through the handler chain as everywhere.
```

### 3.7 Approving a transfer (stage 5)

```mermaid
sequenceDiagram
  participant P as Planner
  participant D as TransferDetailPage
  participant C as InventoryClient
  participant S as Inventory API
  P->>D: opens a proposed transfer
  D->>C: GET /api/v1/inventory/transfers/{id}
  S-->>D: lines, timeline, allowedActions = [approve, cancel]
  Note over D: Only the actions the server allows are offered<br/>(policy, brand scope, state machine).
  P->>D: Approve, then Confirm
  D->>C: POST /transfers/{id}/approve
  alt stock allows it
    S-->>D: 200, status approved, firm reservations at the donor
  else donor below safety stock
    S-->>D: 409 SS201 with the server's message
    Note over D: shown under the buttons with "Reference: trace id"
  end
```

### 3.8 Logging engine hours and following the kit (stage 6)

```mermaid
sequenceDiagram
  participant E as Service engineer
  participant M as MachinePage + EngineHoursEntry
  participant O as ServiceOrderPage
  participant F as Fleet API
  participant I as Inventory (events)
  E->>M: Log engine hours (decimal keypad)
  Note over M: EngineHoursInput checks first: a number, at most one decimal,<br/>not below the last reading, not before it, not in the future
  M->>F: POST /machines/{id}/readings (time fixed per attempt)
  alt a rule is broken on the server
    F-->>M: 422 SS100–SS104
    Note over M: a plain sentence from the resources, never the code,<br/>with "Reference: trace id"; focus back on the field
  else stored
    F-->>M: 201, the orders the reading drafted
    F->>I: ServiceOrderDrafted (outbox)
  end
  E->>O: opens the drafted order
  O-->>E: kit "Reserving parts…" (polite live region)
  loop every 2 s, at most 30 s (KitRefresh)
    O->>F: GET /service-orders/{id}
  end
  I-->>F: ServiceKitReserved
  O-->>E: "Kit reserved"; Start, Complete, Cancel from allowedActions
```

A retry after a lost answer sends the identical reading (same time and hours), which the server answers as a replay
instead of storing it twice. A 409 on an order shows the server's sentence and reloads the order, so the screen shows
the state it moved to. If the hub never answers, the page stops asking after 30 seconds and says so.

### 3.9 Approving a purchase order (stage 7, PR 7r1)

```mermaid
sequenceDiagram
  participant A as Author (planner or brand manager)
  participant B as Brand manager of the lines' brands
  participant D as PurchaseOrderPage
  participant S as Procurement API
  A->>D: opens the order they submitted (above the threshold)
  D->>S: GET /api/v1/procurement/purchase-orders/{id}
  S-->>D: allowedActions = [cancel], approveBlockedBy = four-eyes sentence
  Note over D: no Approve button; the server's sentence says why<br/>(an approver outside the brands gets the brand-scope sentence)
  B->>D: opens the same order
  S-->>D: allowedActions = [approve, returnToDraft, cancel], priceChanges
  Note over D: a changed supplier price is shown with both prices;<br/>only a draft is re-priced, by the audited Refresh prices
  B->>D: Approve, then Yes
  D->>S: POST /purchase-orders/{id}/approve, If-Match: version read
  alt nobody changed it meanwhile
    S-->>D: 200, released (APPROVED), history entry "Approved"
  else changed meanwhile
    S-->>D: 409 Database.ConcurrencyConflict
    Note over D: the order is reloaded and the user decides again
  end
```

An order at or below its currency's threshold is released at submit without an approver; the page shows the server's
note, "Released automatically: below the EUR threshold", and the timeline says "Released", never "Approved". Return to
draft and cancel ask for a reason, which the history panel shows with the colleague who gave it.

### 3.10 Receiving goods at the dock (stage 7, PR 7r3)

```mermaid
sequenceDiagram
  participant K as Warehouse keeper (phone)
  participant R as NewGoodsReceiptPage
  participant S as Procurement API
  participant I as Inventory (events)
  R->>S: GET /bff/me (the keeper's hubs) and the hub lookup
  Note over R: the keeper's hubs come first; a keeper with one hub has it chosen
  K->>R: supplier that delivered
  R->>S: GET /goods-receipts/receivable-lines?supplierId&warehouseId
  S-->>R: open lines of released orders, earliest expected first
  Note over R: each quantity starts at the open quantity, which is also the field's maximum;<br/>Skip sets a line to zero, a partial delivery lowers it
  K->>R: Post receipt
  R->>S: POST /goods-receipts
  alt accepted
    S-->>R: 201, the receipt (final)
    S->>I: GoodsReceiptPosted (outbox), one RECEIPT_PO per line
  else refused (SS403 over-receipt, SS302 another hub, SS300 order closed)
    S-->>R: the server's sentence; the open lines are read again
  end
```

### 3.11 Giving an employee rights (stage 7, ADR 0026)

Rights are never edited on an account: the position gives roles, and an assignment as a responsible employee gives brand scope or hub access. E2E scenario A runs this flow.

```mermaid
sequenceDiagram
  participant A as Administrator (desktop)
  participant E as EmployeesPage / ResponsibilitiesPage
  participant Id as Identity API
  participant Inv as Inventory API
  participant U as Employee's open session
  A->>E: /admin/employees: new position for the employee
  E->>Id: PUT /api/v1/identity/employees/{id} (If-Match)
  Note over Id: roles from the position's template; the account's security stamp rotates
  A->>E: /admin/responsibilities: brand manager of a brand
  E->>Inv: PUT /api/v1/inventory/brands/{id}/responsibles
  Inv-->>Id: ResponsibilitiesChanged (event), projection and stamp rotation
  A->>E: /admin/users: rights with their origin (position, brand, hub)
  Note over U: within 30 seconds the session check ends the old session;<br/>the next sign-in carries the new roles and brands
```

### 3.12 Importing a catalogue and archiving a record (stage 7, ADR 0025)

The same panel serves every catalogue. E2E scenario C runs this flow on the warehouses.

```mermaid
sequenceDiagram
  participant P as Planner
  participant C as CatalogPage + CsvPanel
  participant S as Module API
  P->>C: Template (GET .../csv/template), fill it in
  P->>C: Import with dry run
  C->>S: POST .../csv?dryRun=true
  S-->>C: created / updated / unchanged and every row error; nothing written
  P->>C: Apply
  C->>S: POST .../csv
  alt errors at most 5 % of the rows
    S-->>C: applied; the owning module publishes the change, every copy follows
  else more than 5 %
    S-->>C: nothing written, every error by line and column
  end
  P->>C: Archive a record (If-Match)
  C->>S: POST .../{id}/archive
  alt still in use
    S-->>C: 409 SS501 with every reason (the database refuses for the same reasons)
  else unused
    S-->>C: archived; pickers stop offering it, copies mark it archived
  end
```

### 3.13 Deciding a recommendation (stage 8, PR 8j, #14)

The page filters by status and kind, and by hub code and a part number or name fragment (#545), so one card can be found
among the decided cards of earlier runs; the hub and part filters apply while typing, as every list's search (#662). Supplier and brand
are searched in their catalogues, and the page says how many recommendations match, not only how many it loaded (#657).

**A click never decides a card the user did not see (#662).** From the first keystroke in a filter until its cards are shown,
every accept button, single and batch, is disabled. The old cards stay in place meanwhile, an answer that arrives after a later
filter's request is ignored, and after other cards have taken the old ones' places the buttons wait another 0.4 s for a click already
on its way. The count and "Accept all matching the filter" use the filter of the visible cards, and a selection keeps only the cards
still shown.

**Accepting purchases in batches (#657).** Every open purchase has a checkbox; one that a batch cannot accept has it disabled
with the reason beside it. "Select all shown" chooses the cards on the page, "Accept all matching the filter" asks the preview
endpoint. The confirmation (`BatchAcceptDialog`) shows lines, suppliers, the total in EUR and what is left out and why, and
sends exactly those ids and versions in requests of at most 100 with the progress. The result says how many were accepted and
names each refused one with its reason; "accepted" is always "recorded, awaiting fulfilment". When a request fails, the page
says how many results are unknown and how many were not sent. For planners: [the guide](../guides/PURCHASE_RECOMMENDATIONS.md).

E2E scenario D runs this flow: the planner (tablet) runs the forecast, the brand manager of the part (desktop) explains and
accepts, the hub's keeper (phone) dispatches the transfer.

```mermaid
sequenceDiagram
  participant B as Brand manager
  participant R as RecommendationsPage
  participant F as Forecasting API
  participant I as Inventory (event)
  B->>R: Open recommendations (open, by kind)
  R->>F: GET /recommendations
  B->>R: Explain calculation
  R->>F: GET /recommendations/{id}/explanation
  R-->>B: drivers (a)-(d), method, forecast, lead time, donor or supplier
  B->>R: Accept (or change with a reason, or reject)
  R->>F: POST /recommendations/{id}/accept (If-Match)
  F-)I: TransferRequested
  R-->>B: accepted, awaiting fulfilment until Inventory answers
```

### 3.14 Selling over the counter (stage 9, PR 9e, #479)

E2E scenario E (9e2) runs this flow: the keeper sells on a phone, the planner sees the movement on a tablet, the brand
manager finds the position on a desktop. The sale counts as demand for the next forecast run.

```mermaid
sequenceDiagram
  participant K as Keeper
  participant P as StockPositionPage
  participant I as Inventory API
  participant F as Forecasting (copy)
  K->>P: Open the stock position of the own hub
  K->>P: Units sold, receipt number, Record sale
  P->>I: POST /api/v1/inventory/sales
  I->>I: inventory.record_counter_sale (permission, hub, stock)
  I-->>P: 201: the movement and the position after it
  I-)F: DemandWeekChanged (the week's demand, published by inventory.demand-publish)
```

The footer of every page shows the deployed version from `GET /bff/version` (the release tag after a release deploy,
ADR 0009 amendment 6).

## 4. Forms and validation

- Form models (`LoginForm`) convert to the API request (`LoginRequest`) and are validated with the **same
  FluentValidation validator** the server uses, from `SmartSpare.ApiContracts`. The rules can't drift apart, and the
  server validates again: the client's check is for the user, not for security.
- `MudForm` validates per field as the user types (`Immediate`, `ValidationDelay = 0`). Submit validates the whole
  form and sends nothing when it is invalid (bUnit `Empty_fields_show_the_shared_validator_messages_and_send_nothing`).
- Inputs carry `autocomplete` hints (`username`, `current-password`) so password managers work.
- The validators' default messages are plain sentences with the form's own labels (`PlainLanguage` in `SmartSpare.ApiContracts`,
  #662): "Reason is required.", not "'Reason' must not be empty." The API answers with the same text. A rule's own `WithMessage`
  or `WithName` wins, for example "Choose a part for every line.".
- A select of a record starts empty (`T="short?"`), never at "0" (bUnit `A_select_of_a_record_starts_empty_not_at_zero`), and a form
  names everything missing at once.
- A panel that a list's button opens (a catalogue's edit and new forms, the history, the confirmations) starts with `PanelHeading`
  (#662): opening it moves the focus to the heading and scrolls to it, and Save, Cancel or closing leads back to the button of the
  row, also after the list has loaded anew. It jumps without animation, so `prefers-reduced-motion` needs no other path
  (`PanelFocusTest`, 390 and 1280 px).
  A history that is always on its page (`HistoryPanel` with `AlwaysShown`, the purchase order) never takes the focus.
- The list pages' search box is one component, `SearchField` (`SmartSpare.Web.Shared`): stock, machines, employees,
  positions, users, transfers, recommendations and every catalogue. The search runs when typing pauses for 400 ms, when the field is left (Tab or a
  tap elsewhere) and when it is cleared, and a text already searched is not searched again. Before #608, leaving the
  field within the debounce kept the text but dropped the search (bUnit
  `Leaving_the_search_field_before_the_debounce_runs_the_search_once`; `StockScreensTest` presses Tab right after
  typing).

## 5. Error handling

| Response | What the user sees | Where |
|---|---|---|
| 400 with a known `code` (`SS-AUTH-001`, `SS-AUTH-002`, …) | A specific, localized message with "Reference: \<trace id\>" | `ProblemMessages` |
| 400/404/409/422 business error | The server's `detail` with the reference | `ProblemMessages` |
| 401 | Full reload to the sign-in page with the current page as return URL | `UnauthorizedHandler` |
| 403 | Snackbar "not allowed" with the reference; the page stays | `UnauthorizedHandler` |
| 404 on a page address | The page "This page doesn't exist." with status 404, signed in or not (`NotFoundPage` in `SmartSpare.Bff`); `/api` and `/bff` keep ProblemDetails | `NotFound.razor` |
| 403 on a page address | The page `/no-access` | `NoAccess.razor` |
| 429 | "Too many attempts. Wait a minute and try again." | `ProblemMessages` |
| 500/503 | A generic message with the reference, never internal details | `ProblemMessages` |

Responses are values (`ApiResult<T>`), not exceptions, so a page always decides what to show. The reference is the W3C
trace id the server puts into every ProblemDetails (#60); [TRACING.md](../operations/TRACING.md) follows it to the logs
and the trace.

## 6. Loading states

- **Before WebAssembly runs**, the server-prerendered page is visible at once. Interactive elements expose
  `data-interactive="true"` once the client has taken over, which the end-to-end tests wait for.
- **Sign-in page:** a progress bar while it checks for an existing session (`/bff/me`), and a busy, disabled button
  with a spinner while signing in (bUnit `While_signing_in_the_button_is_busy_and_disabled`), so there is no double
  submit.
- **Business pages:** the grid's loading row ("Loading parts…") while the server answers, and an empty state when
  nothing matches ("No parts match the search.") or the call failed (bUnit
  `While_the_server_answers_the_grid_shows_that_parts_are_loading`). Prerendering doesn't call the API; the grid loads
  once WebAssembly runs and the session cookie can be used. Later pages follow the same convention.
- **Cold start** (production scales to zero): the gateway's `/warmup` wakes the services before a session (STAGE_4_PLAN
  8.7).

## 7. Responsive layout

- **One page header** (#662): the area's title, then the area's tabs, then the page's title. The area's title is the page's only H1
  and stands in the tabs component (`FleetTabs`, `InventoryTabs`, `ProcurementTabs`, `ForecastingTabs`, `OrganisationTabs`), so a page
  cannot order them differently; the page's title is an H2 and its panels are H3. `PageHeaderAndDateTests` checks the source of every
  page, `DirectAddressTest` every page in the browser.
- **One way to write a date** (#662): "4 Feb 2027" and "4 Feb 2027, 14:05", through `Dates` (`ToDay`, `ToMoment`, `ToShortDay` on a
  chart's axis) and `Dates.DayFormat` in every date picker; `Dates.Readable` does it for the values in a record's history. No reader can mistake the month for the day. The audit ledger's "Change" column keeps the stored values as they are. Times are the browser's local
  time (#313). The API and the CSV files keep ISO 8601. One exception: the time of an engine-hours reading is entered in the
  browser's own date-and-time field, the quickest on a phone, which writes it in the browser's order.
- MudBlazor's breakpoints: `MudContainer` widths, `MudGrid` items that stack on small screens. The drawer is
  *responsive*: docked beside the content on wide screens, an overlay opened from the app bar's menu button on phones.
- The sign-in page uses a narrow centred layout (`LoginLayout`) that fits a phone.
- **Checked on a phone viewport:** Playwright `MobileLayoutTest` at 390 × 844 (touch, 3× scale). The sign-in page,
  the home page and the Inventory page with the parts grid loaded have no horizontal scroll, and the menu opens from
  the app bar and leads to an area. On a phone the grid shows each part as a stacked card (`Breakpoint.Sm`).
  Screenshots are in `TestResults/e2e/mobile-*.png`.
- **The engineer's tablet** (stage 6): the machine card (WF03) and the order detail keep their main action at the
  bottom of the screen below the md breakpoint (`bottom-action`), touch targets are at least 44 px (`touch-target`),
  tables that would be too wide fold into two or three columns, and the Fleet tabs wrap. Playwright
  `FleetScenarioTest` runs the whole service scenario at 1280 × 800, 820 × 1180 and 390 × 844 and fails if a page
  scrolls sideways.

**Accessibility** (WCAG 2.1 AA target): ARIA labels on icon buttons, real labels on every field, a visible focus
outline for keyboard focus (`:root :focus-visible`, which also beats MudBlazor's own `outline: none` on buttons), focus
moved to the page heading on navigation (`FocusOnNavigate`, `tabindex="-1"`) without a ring, because Tab never reaches
it (`:focus:not(:focus-visible)`, checked by the E2E scenario), colours with sufficient contrast, statuses shown as
icon + text, not colour alone (`StatusChip`, bUnit-tested), status filters as buttons with `aria-pressed`, and the kit
status of an order as a polite live region.

## 8. Tests

| Level | Project | What it covers |
|---|---|---|
| Components (bUnit) | [`tests/SmartSpare.Web.Tests`](../../tests/SmartSpare.Web.Tests) | Sign-in form: shared validator messages, busy state, the generic failure with its reference, return URL and open-redirect protection; menu per role; redirect to sign-in; 401 and 403 handling; antiforgery header on unsafe methods; problem messages; status chip; parts grid; stock overview and position (forms by role, `If-Match` version, conflict reload); transfers list, detail (exactly the allowed actions, confirmation, cancel reason, server refusals) and proposal form; import (report, row errors, refusals); user administration and own password change; Fleet: service works (norm hours, review mark, scope and kit by name, confirming a marked work, a kit line without a part refused) and the works with their norm hours on an order; customers (masked names with the reason, no writing without the personal-data permission, anonymise for private farmers only, stale-version reload) and machine models (brand and type by name, duplicate name explained); machines (display name and status badges on the list and the due list, the editable card with VIN, name and hours read-only and its version from `MachineDetails.record`, the duplicate fleet label explained, a stale version reloaded, decommissioning refused with the open orders); machine list and card,
engine-hours entry (decimal keypad, label, rules before sending, SS100–SS104 as sentences, identical retry), due list,
order list with status tabs, order detail (allowed actions, completion hours, cancel reason, conflict reload, kit
refresh and its time-out, shortfall), kit editor (whole kit sent, positive quantities, server refusals), new-order form; the pure rules `EngineHoursInput` and `KitRefresh` |
| End-to-end (Playwright, Chromium) | [`tests/SmartSpare.E2E`](../../tests/SmartSpare.E2E) | `SignInSmokeTest`: redirect, wrong password with reference, sign-in, role menu, no credential readable by scripts, sign-out. `PartsCatalogueTest`: the demo catalogue page by page and a search. `MobileLayoutTest`: phone viewport with the parts grid. `ApiReferenceTest`: `/scalar` under its CSP. `StockScreensTest`: stock overview and position on desktop and phone. `TransferScenarioTest`: a planner proposes and approves a transfer and finds the donor's reservation; the list on a tablet. `ImportScreenTest`: a catalogue upload through the screen. `FleetScenarioTest`: an engineer logs hours that make a service due, follows the kit until it is reserved, starts and completes the order and sees the kit issued, on desktop, tablet and phone, with the focus checks |
| Server side of the client | [`tests/SmartSpare.Host.IntegrationTests`](../../tests/SmartSpare.Host.IntegrationTests) | Cookie flags, antiforgery, CSP and the import-map hash, the principal handed to the client, rate limiting |

The bUnit tests run in the "Build and test" CI job and the Playwright tests in the "End-to-end smoke test" job (`tools/check.sh e2e`, real host on Kestrel, PostgreSQL in Testcontainers, demo data, headless Chromium).

## 9. Performance

Direction 3 of the front-end rubric, after the expert review of 11 December 2026 ("no lazy loading, no web workers, no
other signs of performance work"): issues #582 (measurement), #583 (code splitting), #584 (bundle size), #585
(rendering), #586 (Web Worker).

### 9.1 How it is measured

- **Lighthouse 12** (`npx lighthouse@12`, headless Chrome on the developer machine), against **production**, three runs
  each, the median reported: `--preset=desktop` for desktop, the default (Moto G Power emulation, slow 4G, 4× CPU
  slowdown) for mobile. The sign-in page is public; the signed-in pages need a demo account and the services warm.
- **Download size:** `dotnet publish src/Web/SmartSpare.Web.Client -c Release`, then the sizes of `wwwroot/_framework`:
  raw and the precompressed Brotli file the gateway serves.

### 9.2 Baseline (11 December 2026, 00:10 UTC, production at `2c60b08`)

| Page | Performance | FCP | LCP | TBT | Transferred |
|---|---:|---:|---:|---:|---:|
| Sign-in, desktop | **72** (71, 72, 72) | 1.0 s | 1.05 s | 0.63 s | 4,803 KiB |
| Sign-in, mobile | **40** (40, 40, 40) | 4.9 s | 4.9 s | 3.6 s | 4,803 KiB |

Accessibility 100 and best practices 100 on both. What limits it: starting the .NET runtime in the browser
(`blazor.web.js` evaluates for 5.1 s of main-thread time on the mobile profile) and MudBlazor's 623 KiB stylesheet, which
blocks rendering and was served **uncompressed** (#584). The signed-in pages were not measured that night: the demo
accounts' passwords are the owner's.

**Download size before the work:** 64 files in `_framework`, 13,745 KiB raw, **4,013 KiB Brotli**. The largest:
`dotnet.native.wasm` 954 KiB, `System.Private.CoreLib` 555, MudBlazor 538, ICU data (`icudt.dat`) 322,
`SmartSpare.Web.Client` 271, FluentValidation 152, `SmartSpare.ApiContracts` 148, `System.Text.Json` 130 (KiB, Brotli).

### 9.3 Code splitting and lazy loading (#583)

The area projects of section 2 are marked `BlazorWebAssemblyLazyLoad` in the client. `Routes.razor` looks the route up in
`LazyAreas` and loads its assembly in `OnNavigateAsync` with `LazyAssemblyLoader`, adding it to the router's
`AdditionalAssemblies`; while it loads, `<Navigating>` shows a progress bar and "Loading this part of SmartSpare…". The
gateway and the local `SmartSpare.Host` register every area (`AddAdditionalAssemblies`) and the router adds them all on the server,
so a deep link or a refresh is prerendered and routed at once, and the browser loads only that area to continue. The
trimmer keeps each area whole (`TrimmerRootAssembly`), with what it uses from the shared libraries, since no code loaded
at start references an area's types.

| Assembly (Brotli) | Before | After |
|---|---:|---:|
| `SmartSpare.Web.Client` (at start) | 270.6 KiB | 24.6 KiB |
| `SmartSpare.Web.Shared` (at start) | — | 72.3 KiB |
| Fleet / Inventory / Procurement / Organisation / Forecasting / Audit / Reporting (lazy) | — | 67.5 / 60.3 / 55.2 / 38.4 / 34.0 / 9.0 / 7.0 KiB |
| **Downloaded at start** | 4,013 KiB | **3,843 KiB** (−170 KiB) |

The seven areas together are about 100 KiB larger than the code they replace (each compresses on its own), but a user
downloads only the areas they open: a keeper who works in Inventory never fetches Fleet, Procurement or Organisation.
The app's own code is a small part of the download; the runtime, the base class library and MudBlazor are the rest
(#584).

**Tests:** `LazyAreasTests` (every page of an area is routed to its own assembly, the shell's pages stay in the client,
the shared library holds no page, the route map by whole segments); `CodeSplittingTest` (Playwright: after sign-in no
area's assembly was requested; opening Inventory from the menu requests Inventory's and no other; a deep link to
`/fleet/machines` requests Fleet's and renders the page).

### 9.4 Bundle size and how the files are served (#584)

| Check | Finding | Change | Saved |
|---|---|---|---|
| Compression actually served by the gateway | `MapStaticAssets` serves the app's and the framework's files as Brotli, but **MudBlazor's fingerprinted stylesheet and script went out uncompressed**: the static-assets manifest gives a package's fingerprinted routes no Brotli or gzip variant (its plain routes have them). Measured on production with `tools/static-assets-check.sh` | `App.razor` references MudBlazor by its plain path, which is served compressed and revalidated by its ETag; `tools/static-assets-check.sh` runs after every gateway deploy (`tools/smoke-test.sh`) and fails on any uncompressed stylesheet or script | stylesheet 638 → 43 KiB, script 75 → about 20 KiB on every first load; the stylesheet is render-blocking |
| Cache-Control | fingerprinted files `max-age=31536000, immutable`; plain ones `no-cache` with an ETag (304 when unchanged) | none needed; the check above requires `immutable` on every fingerprinted file | — |
| Trimming | the default for Blazor WebAssembly publish (`TrimMode=partial`: the framework is trimmed, packages that are not marked trimmable are kept whole). Full trimming of MudBlazor and FluentValidation was not tried: both use reflection, and a missing member would fail only in production | the lazy areas are trimmer roots (9.3) | — |
| `InvariantGlobalization` | **not possible**: the client sets the culture en-US for its texts and numbers, and `CultureInfo.GetCultureInfo("en-US")` would throw (the dates no longer need a culture since #662) | none | — |
| ICU data | all cultures are loaded (`BlazorWebAssemblyLoadAllGlobalizationData`, STAGE_3_PLAN 8.6): 322 KiB. One shard would be 144–249 KiB, but the shard follows the browser's language unless the client starts with `applicationCulture`, which needs a start script under the CSP | #589 | (100–180 KiB, not taken) |
| Unused packages | the client references MudBlazor, `Components.WebAssembly`, `.Authentication` (the authentication state from the server) and `Localization`, all used; the area libraries add none | none | — |
| The sign-in page's HTML | 21 KiB uncompressed | kept: it carries the antiforgery token, and compressing secrets with attacker-influenced text in one response is the BREACH risk | — |

**At start, per file (Brotli, KiB):** before the work 4,013 in `_framework` plus 638 + 75 for MudBlazor; after 4b and 4c
3,843 plus 43 + about 20. The rest is the .NET runtime (`dotnet.native.wasm` 954), the base class library
(`System.Private.CoreLib` 555), MudBlazor's assembly 538 and ICU 322, which the app cannot shrink without the changes
rejected above.

### 9.5 Rendering: virtualization and memoization (#585)

MudBlazor's paged tables (`ServerData`) already render one page at a time, so virtualization went where a list is
rendered whole:

| Where | What was wasteful | Change |
|---|---|---|
| Recommendations (up to 100 cards) | the cards were the page's own markup, so every change of the page (opening an explanation, the decision form, a filter) rendered all of them | `RecommendationCard`: one component per card with `@key` (the recommendation id) and a `ShouldRender` that compares a snapshot of what the card shows; the snapshot of the first render is taken in `OnInitialized`, since `ShouldRender` is not asked before it |
| A model's series choices (up to 200 rows) | every row rendered | `<Virtualize>` in a scrolling table with a fixed header: 106 of 200 rows rendered (the rows in view and the overscan) |
| `DriverBar` (four drivers on every card) | the segments and the accessible summary were computed three times per render | computed once in `OnParametersSet` |
| KPI dashboard | each card's figure, target, "as of" and breakdown notes formatted on every render | computed once when the figures load (`KpiView`) |

**Measurement** (`RenderingPerformanceTests`, bUnit on the developer machine, three runs each): opening one explanation
among 100 cards rendered **100 cards and took 2.78–2.94 s** before (the change emulated by letting every card render) and
renders **1 card in 0.33 s** after. The test asserts the counts (1 of 100 cards; fewer than 200 rows), not the times.

### 9.6 Web Worker: the CSV check off the UI thread (#586)

Every catalogue's CSV import first checks the file's structure in a Web Worker that runs .NET ([ADR 0037](../adr/0037-lazy-loaded-areas-and-the-web-worker.md)):
`CsvCheck` in C# (records, quotes, the header's field count, empty or repeated codes, the row limit) exported with
`[JSExport]`, a module worker that starts the app's own runtime from the browser's cache, and `CsvWorker` with a fallback
to the page. The panel shows a progress line while it runs, then "Checked N rows of M columns … in a background worker in
X ms" and the findings by line; an unreadable file is not uploaded. **Measured:** 50,002 rows in 416 ms with the UI
thread free (a 10 ms timer on the page ticked 41 times meanwhile).

### 9.7 Lighthouse after the work (#582)

The same method as 9.2, repeatable: `tools/lighthouse.sh <url>` (three runs per page and form factor, the median; with
`DEMO_USER_PASSWORD` also `/forecasting/recommendations` and `/inventory` as the planner, through the session cookie), or
on production `gh workflow run lighthouse.yml --ref main` (summary and reports as an artifact). The work of 9.3–9.6 and
the theme reach production with the daily deploy; the results are recorded here after it.

**What to expect, honestly:** desktop should rise above the baseline of 72, mostly from the compressed MudBlazor
stylesheet (9.4), which was render-blocking. Mobile was 40 with a total blocking time of 3.1–3.7 s, nearly all of it the
browser starting the .NET runtime (`blazor.web.js`: 5.1 s of main-thread work on the emulated phone). Code splitting
moves only the app's own 170 KiB; the runtime, the base class library and MudBlazor stay, so mobile is not expected to
reach 90 without changes outside this work (an interactive server render mode for the first page, or rendering the
sign-in page statically), which ADR 0006 rejected for scaling reasons.

### 9.8 The signed-in pages (#582, 11 December 2026)

Read from the reports of `lighthouse.yml` run 48738776059 (planner signed in, emulated phone unless stated). The three
biggest opportunities, with Lighthouse's estimates:

| # | Opportunity | Estimate | Today |
|---|---|---|---|
| 1 | Main-thread work of starting .NET: `dotnet.native.js` and `blazor.web.js` evaluate for 8–10 s (TBT 5.5–8.9 s) | most of TBT on every page | **not changed**: the runtime's start is the architecture (ADR 0006); the levers left are the ICU shard (#589) and a smaller first assembly set |
| 2 | Recommendations: the largest paint is a card's text, after all 200 cards render (LCP 22.0 s mobile, 4.0 s desktop) | LCP −19.5 s mobile, −2.8 s desktop | **fixed**: the cards render 24 at a time with "Show 24 more"; the list is still loaded whole, so filters and counts are unchanged |
| 3 | Text compression: the API's JSON goes uncompressed (recommendations 98 KiB, parts 9 KiB) and so do the pages (22–52 KiB) | 0.3–0.75 s FCP/LCP | **fixed for the API**: Brotli or gzip on `/api` JSON (`ApiResponseCompression`). The pages and `/bff` stay uncompressed: they carry the antiforgery token (BREACH) |

Also seen, not changed today: the render-blocking MudBlazor stylesheet (0.3–0.45 s, 41 KiB of it unused on these pages),
and a layout shift of 0.295 on `/inventory` when the table's rows replace the empty prerendered body. The after-figures
come from the run after tonight's deploy.

### 9.9 Simulated and observed LCP (#582, 12 December 2026)

Lighthouse reports two different largest-paint figures, and only one of them is in its score:

- **Simulated LCP** (the "LCP" column, and the one the score uses). The runs use `throttlingMethod: simulate`: Chrome
  loads the page at full speed, and Lighthouse's model (Lantern) then replays the recorded request graph as if on slow 4G
  (about 1.47 Mbps down, 150 ms round trip) with a 4x slower CPU, and estimates when the largest element would have
  painted. Everything the element waits for is in the chain.
- **Observed LCP** (the "LCP observed" column, `observedLargestContentfulPaint` in the report). What the run itself
  measured on the unthrottled runner. It shows where the element really appears, not what a slow phone would see.

On `/forecasting/recommendations` the two differed by a factor of five (run 48824912895, mobile): **21.9 s simulated,
4.2–4.4 s observed.** The largest element was a card title, which exists only after the .NET runtime (4.04 MB in 67
files) has downloaded and started and the list has loaded (`GET /api/v1/forecasting/recommendations`, about 180 ms and
23.6 KB compressed, no cold start). At Lantern's download speed the runtime alone takes about 22 s, so the simulated LCP
is mostly that download. The number of cards and the size of the JSON barely enter it, which is why rendering the cards in
steps (9.8, row 2) and compressing the JSON (row 3) left it unchanged. `/login` and `/inventory` score better because
their largest element is in the prerendered HTML: their LCP equals their first paint.

**The fix:** the recommendations page now prerenders a short introduction under its heading, a paragraph larger than a
card title on every form factor, so its largest paint is in the server-rendered HTML and lands at the first paint. When
the WebAssembly app takes over, the paragraph is rendered again at the same size, which is not a new, larger candidate,
and the cards that follow are smaller. The API call stays skipped while prerendering (no session cookie there).
`tools/lighthouse.sh` prints both figures, so the simulated value is never read as the measured one.

**After the deploy** (`lighthouse.yml` run 48968160002, 12 December 2026, production at `450b3ed2`, the demo rebuilt just
before; the same method, the median of three runs):

| Page | Form factor | Performance (runs) | FCP | LCP (simulated) | LCP observed | TBT |
|---|---|---:|---:|---:|---:|---:|
| /login | desktop | 71 (70, 71, 71) | 0.63 s | 0.63 s | 0.62 s | 0.84 s |
| /login | mobile | 68 (68, 68, 68) | 1.53 s | 1.53 s | 0.64 s | 4.25 s |
| /forecasting/recommendations | desktop | 63 (62, 63, 63) | 0.50 s | 0.50 s | 0.58 s | 1.43 s |
| /forecasting/recommendations | mobile | 65 (65, 65, 67) | 1.68 s | 1.68 s | 0.58 s | 6.88 s |
| /inventory | desktop | 44 (43, 44, 44) | 0.63 s | 0.63 s | 0.61 s | 1.38 s |
| /inventory | mobile | 51 (52, 49, 51) | 1.68 s | 1.68 s | 0.66 s | 6.87 s |

On the recommendations page the simulated LCP fell from 21.89 s to **1.68 s** on mobile and from 3.82 s to **0.50 s** on
desktop (run 48824912895 before), the observed LCP from 4.2–4.4 s to **0.58 s**, and the score from 39 to 65 (mobile)
and 43 to 63 (desktop): the largest paint is now the prerendered introduction, so LCP equals the first paint, as on
`/login` and `/inventory`. No page reaches 90. What is left is total blocking time (4.3–6.9 s on the emulated phone),
nearly all of it starting the .NET runtime (9.7, 9.8, ADR 0006); `/inventory`'s desktop score is also held by its layout
shift (9.8). The remaining lever within the architecture is the ICU shard (#589). #582 is closed with these figures.

## 10. Theming

Light and dark (Direction 4 of the rubric; expert review of 11 December 2026, #587).

- **Palettes:** `SmartSpareTheme` holds `PaletteLight` (unchanged) and `PaletteDark`: background #121212, surfaces #1E1E1E,
  light text (#E6E6E6, secondary #B3B3B3), light tints for the colours (primary #90CAF9, secondary #80CBC4, error
  #EF9A9A, success #A5D6A7, warning #FFCC80, info #81D4FA) with near-black text on them, the app bar #102A43.
- **Contrast:** `ThemeContrastTests` computes the WCAG 2.1 contrast ratio of 23 pairs in both themes (text on background
  and surface, secondary text, the app bar, primary used as text, the contrast text on every colour): all at least 4.5:1.
  Status is never shown by colour alone (icons and words, section 7), so it holds in both themes. The keyboard focus ring
  uses the theme's primary colour (`app.css`), 7:1 or more on either background.
- **Charts:** the driver bar and MudBlazor's charts take their colours from the palette's CSS variables, so they switch
  with the theme.
- **Choosing:** the default follows the system's `prefers-color-scheme` (`MudThemeProvider.GetSystemDarkModeAsync`). The
  sun/moon button in the app bar (`data-testid=theme-toggle`, with an `aria-label` naming the theme it switches to and
  `aria-pressed`) toggles it, and the choice is kept in the browser's localStorage (`wwwroot/js/theme.js`, every access
  in `try/catch`, so a refused storage only means the choice lasts for the page). The sign-in page follows the same
  choice.
- **Tests:** `ThemeContrastTests` (bUnit project); `ThemeToggleTest` (Playwright: a browser preferring dark starts dark,
  the toggle switches to light, the choice survives a reload).

## 11. Adaptive UI

The Adaptive UI (Web/Mobile) criterion (#604). The UI design specification is
[docs/ui/UI_DESIGN_SPECIFICATION.pdf](../ui/UI_DESIGN_SPECIFICATION.pdf). Its HTML source is next to it, and it is
generated by `tools/ui_spec.py`, not drawn by hand. It holds:
- the rubric mapping;
- the design tokens;
- the component library with every state;
- the main screens on phone, tablet and desktop.

The screenshots are in [docs/ui/screenshots](../ui/screenshots/README.md).

**Device matrix.** Screenshots and checks use the same devices. Each screenshot has the device's physical resolution:
its CSS viewport times its scale factor.

| Device | CSS viewport | Scale | Orientations | Screenshots (`ui-screenshots.yml`) | Checks (`AdaptiveUiTest`) |
|---|---|---:|---|---|---|
| Phone | 390 × 844 | ×3 | portrait, landscape | yes | yes, with touch |
| Tablet | 820 × 1180 | ×2 | portrait, landscape | yes | yes, with touch |
| Desktop | 1440 × 900 | ×2 | landscape | yes | yes |
| Desktop at 200 % zoom | 720 × 450 | ×4 | landscape | yes | yes |
| Large screen | 2560 × 1440 | ×1 | landscape | yes | no |
| Ultrawide | 3440 × 1440 | ×1 | landscape | yes (home, recommendations, stock) | no |
| 4K | 3840 × 2160 | ×1 | landscape | yes (the same) | no |
| Galaxy Z Fold5 folded | 344 × 882 | ×2.625 | portrait | yes (home, recommendations, stock, menu) | yes, with touch |
| Galaxy Z Fold5 unfolded | 690 × 829 | ×2.625 | portrait | yes (the same) | yes, with touch |
| Surface Duo, one screen | 540 × 720 | ×2.5 | portrait | yes (the same) | yes, with touch |
| Surface Duo, both screens spanned | 1114 × 720, hinge at 540–574 | ×2.5 | spanned | yes (the same), hinge emulated | yes, with touch and the hinge |

**Foldables** are widths like any other to the layout: the Fold5 folded and the Duo's single screen are phones (below
sm, with the bottom navigation), the Fold5 unfolded is sm and the spanned Duo is md (the drawer beside the content).

**The spanned Duo is hinge-aware.** Spanned, the Duo's two 540 px screens lie either side of a 34 px hinge, and the
browser reports them as two viewport segments side by side (CSS Viewport Segments: `horizontal-viewport-segments: 2` and
the `env(viewport-segment-*)` variables). `app.css` then places the navigation exactly on the left screen and the page
exactly on the right one, so no control or text sits on the seam: the drawer is as wide as the first segment, the main
content starts at the second segment's left edge and is as wide as it, the page's grid stacks as on a phone (the right
screen is 540 px wide while the breakpoints see 1114 px), the app bar's title stops before the hinge, and a dialog
centres on the right screen. Every other device has one segment, so the rule never applies there, and a browser without
the API shows the continuous md layout as before. `AdaptiveUiTest` emulates the hinge as the browser reports it (the
DevTools protocol's display feature) and its audit's **seam** rule fails on any control or text that reaches into the gap
between the segments; it also fails if the page does not see two segments, so the check cannot pass without the hinge.
`ui-screenshots.yml` takes the spanned shots with the same emulation. The Fold5 unfolded is one continuous screen to the
browser (its fold is not a gap), so nothing changes there.

**Smartwatches are out of scope.** SmartSpare is a stock-planning back office: deciding a transfer, approving a purchase
order or reading a forecast needs tables, filters and an explanation that do not fit a watch face, and none of its users
plans stock from a watch. The smallest screen supported is a 344 px foldable cover screen; nothing is built or tested for a
watch.

**Breakpoints and grid.** MudBlazor's breakpoints: xs below 600 px, sm 600, md 960, lg 1280, xl 1920, xxl 2560.
- Screens lay out on the 12-column `MudGrid` (`MudItem xs/sm/md/lg`) and on flex rows that wrap.
- The content sits in a container of at most 1280 px (`MaxWidth.Large`), so lines stay readable on wide screens.
- The drawer is responsive: over the content with a backdrop below md (phones, tablet portrait, 200 % zoom), docked
  beside it from md (tablet landscape, desktop).
- A wide table scrolls inside its own frame; the page never scrolls sideways.

**Relative units.**
- The theme's type scale is in rem, so it follows the browser's text size and zoom.
- Page gaps and the touch minimums are in rem (`app.css`); widths come from the grid's fractions and percentages.
- MudBlazor's spacing utilities (`pa-N`, `ma-N`) are 4 px steps, the same on every device.

**Touch targets.** On a touch screen (`@media (pointer: coarse)`), every button, navigation link and field has a
minimum of 2.75rem (44 px, WCAG 2.5.5). A desktop with a mouse keeps MudBlazor's dense sizes. Before this rule, the
check found buttons of 31–37 px, navigation links of 41 px and dense fields of 32–40 px.

**Contrast.**
- `ThemeContrastTests` checks the theme's colour pairs.
- `AdaptiveUiTest` computes the contrast of every text on every main screen against its real background, in both
  themes, and requires 4.5:1 (section 10). It found nothing below that.

**Zoom, orientation and keyboard.**
- At 200 % zoom the CSS viewport halves, so the layout takes its tablet or phone form and nothing scrolls sideways.
- Turning the device re-lays out the same page without a reload.
- The viewport meta has `interactive-widget=resizes-content`, so the on-screen keyboard shortens the layout viewport.
  On a short viewport a dialog may use the whole height and scrolls inside (`app.css`). In phone landscape the
  engine-hours field had been hidden behind the dialog's backdrop; it now stays visible above the keyboard.

**Theme and display settings.**
- Light and dark, following the system until the user chooses in the app bar (section 10).
- Text size: small (87.5 %), normal or large (125 %), chosen in the app bar next to the theme switch and kept in the
  browser like the theme (`TextScalePreference`, `display.js`). It sets the root font size, so every rem size of the
  layout follows it. Touch minimums are `max(2.75rem, 44px)`, so they never fall under 44 px at the small scale, and the
  app bar's title is cut with an ellipsis rather than running under its buttons at the large scale. The browser's own
  zoom and text size work as before. The sign-in page keeps the browser's size: the setting belongs to the signed-in
  layout.

**Device detection.** `DeviceService` (`Layout/DeviceService.cs`, `wwwroot/js/device.js`) reads what the browser
reports once the layout is interactive: the CSS viewport, `devicePixelRatio`, `matchMedia('(orientation: portrait)')`
and `matchMedia('(pointer: coarse)')`. It reads them again on every change: a turn, a resize, or a move to a screen of
another density. The pure `DeviceProfiles.Classify` turns a reading into a `DeviceProfile`:
- **form factor:** a phone below sm, or a touch screen whose short side is below sm (a phone turned); a tablet below md,
  or a touch screen below lg; otherwise a desktop;
- **orientation, aspect ratio and density:** "high" from 2 device pixels per CSS pixel.

The layout uses the profile explicitly:
- the bottom navigation is rendered only for a phone in portrait (`DeviceProfile.BottomNavigation`);
- the profile is written onto `<html>` as `data-form-factor`, `data-orientation`, `data-density` and `data-bottom-nav`;
- app.css moves the content above the bar by `data-bottom-nav`, and draws the bar's top border at one device pixel on
  high-density screens by `data-density`.

Before WebAssembly runs (prerendering) there is no profile, and nothing device-specific is shown. The breakpoints and the
media features (pointer, colour scheme) keep the rest of the layout adaptive as before.

**Navigation per device.**
- The app bar, with the menu button, the theme switch and the account menu, is always at the top.
- Below md the menu is a drawer over the content, opened from the menu button. From md it is docked beside the content.
- The engineer's main action stays at the bottom of the screen below md (`bottom-action`, section 7).
- On a phone in portrait (below sm), a bottom navigation bar (`BottomNav`) holds home and the first four areas the user
  may work in, in the menu's order, within thumb reach; each place is 3.5rem high. The drawer keeps every area. The
  content, the one-hand action and the snackbars move up by the bar's height. In landscape, on tablets and on desktops
  the bar is not shown.

**Component library.** The component gallery is at `/admin/components`. It is for administrators only
(`Organisation.Account.Edit`), loads with the Organisation area, is not in the menu and shows no business data. It
renders the components the screens use, with the app's theme.

**Tests** (Playwright, CI job "End-to-end smoke test"):
- `AdaptiveUiTest`, on the main screens (sign-in, home, recommendations, stock, a purchase order, the KPI dashboard
  and the audit ledger), each as the demo user who works there:
  - checked on phone and tablet in both orientations and on the desktop, in both themes: no sideways scroll, no
    overlapping controls or text, 44 px touch targets, 4.5:1 contrast;
  - the navigation reachable on every device and leading to an area;
  - the phone's bottom navigation: at the bottom, 44 px places, a tap opens the area and marks it current, the page's
    last line above it, and not shown in landscape, on the tablet or on the desktop;
  - 200 % zoom;
  - the text scale: chosen in the app bar, kept after a reload, and every main screen on the phone at the large scale;
  - the foldables: every main screen on the four foldable viewports in both themes, and the navigation reachable;
  - device detection: the profile on the page is right for each device, and a turn updates it and hides the bottom
    navigation without a reload;
  - an orientation change on the same page;
  - on the phone, the keyboard (the viewport shortened by its height) never covers the focused field: the sign-in
    fields and the engine-hours dialog.
  Each test lists every violation before it fails.
- `ComponentGalleryTest` captures each component's states on the live component and reads the design tokens and icon
  SVGs from the page. CI uploads them as the `ui-spec` artifact, from which `tools/ui_spec.py` builds the PDF.

**What the specification does not claim** (of the rubric's maximum, three items are met and "any screen type" is partly met):
- smartwatches, by decision: a stock-planning back office is not a watch task (above);
