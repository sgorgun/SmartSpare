# ADR 0037: Lazy-loaded areas of the web client (and the Web Worker)

- Status: Accepted (expert review of the Frontend criterion, 11 December 2026: "no lazy loading, no web workers"; the
  owner's task for the night of 11 December, item 4)
- Date: 2026-12-11
- Relates to: [ADR 0006](0006-frontend-blazor-wasm-mudblazor-bff.md) (Blazor WebAssembly, MudBlazor, prerendering),
  [FRONTEND.md](../architecture/FRONTEND.md) sections 2 and 9, issues #583 (code splitting), #586 (the worker)

## Context

The web client was one assembly: every page of every area downloaded and loaded at start, although most users work in
one or two areas (a keeper in Inventory, an engineer in Fleet). The rubric's Direction 3 asks for code splitting and lazy
loading, and for Web Workers. Blazor WebAssembly lazy-loads whole assemblies (`BlazorWebAssemblyLazyLoad`,
`LazyAssemblyLoader`), so an area must be its own assembly. The app renders with global InteractiveWebAssembly **with
prerendering** on the BFF host, so the server must know every page too.

## Decision

1. **One Razor class library per area**, loaded on its first route: `SmartSpare.Web.Inventory`, `.Fleet`, `.Procurement`,
   `.Forecasting`, `.Reporting` (the KPI dashboard), `.Audit` (the audit ledger), `.Organisation` (`/admin/*`). The client
   keeps the shell: layout, menu, home, sign-in, the user menu and the password page.
2. **`SmartSpare.Web.Shared`** loads at start and holds what several areas use or what must exist at start: the HTTP
   handlers, the texts, the typed API clients (registered in DI at start, before any area loads), the master-data
   components, the status chip, `FleetTabs` and the route map `LazyAreas`. An area references only the shared library,
   never another area; the architecture tests enforce it.
3. **Namespaces do not change:** every library's root namespace is `SmartSpare.Web.Client`, so a page moved between
   projects keeps its namespace and its usings; the folders stay `Features/<Area>`.
4. **Loading:** `Routes.razor` asks `LazyAreas.For(path)` (whole path segments, longest prefix first) and calls
   `LazyAssemblyLoader.LoadAssembliesAsync` in `OnNavigateAsync`, throwing when the navigation is cancelled, and adds the
   assemblies to `AdditionalAssemblies`. `<Navigating>` shows a progress bar meanwhile.
5. **Prerendering, deep links and refreshes:** the gateway and the single host register every area assembly with
   `AddAdditionalAssemblies`, and the router adds them all when it runs on the server, so `/fleet/machines/7` is routed and
   prerendered at once; in the browser only Fleet's assembly loads before the page becomes interactive.
6. **Trimming:** each area is a `TrimmerRootAssembly`, so the trimmer keeps whatever an area uses from MudBlazor, the
   framework and the shared library even though no code loaded at start references it.

## Consequences

- Measured (FRONTEND.md 9.3): the download at start falls from 4,013 to 3,843 KiB (Brotli); the areas, 271 KiB together,
  load only when opened. Most of the download is the .NET runtime, the base class library and MudBlazor, which lazy
  loading cannot move; bundle work (#584) and Lighthouse (#582) take it from there.
- A page added to an area goes into that area's project; a page under a new top-level route needs a `LazyAreas` entry
  (`LazyAreasTests` fails otherwise: every page of an area must be routed to its own assembly). A component two areas
  need moves to the shared library.
- Moving into an area while its assembly downloads shows the progress bar for a moment; on a deep link the prerendered
  page is replaced by it until the area has loaded.
- Tests: `LazyAreasTests` (bUnit project), `CodeSplittingTest` (Playwright: nothing at start, Inventory on its route,
  Fleet on a deep link), the architecture tests of the web projects.

## The Web Worker (#586)

**Decision.** The CSV import of every catalogue checks the file's structure in a **Web Worker running .NET** before it
is sent, following the .NET 10 "DotNetOnWebWorkers" pattern (the `blazorwebworker` template is .NET 11 only):

1. `CsvCheck` (pure C#, `SmartSpare.Web.Shared/Workers`): records and fields as RFC 4180 reads them, the server's delimiter
   rule, the header's field count on every record, a non-empty and unique code, the 50,000-row limit.
2. `CsvCheckWorker.Check` is a `[JSExport]` method (strings in, source-generated JSON out).
3. `wwwroot/js/csv-worker.js` is a module worker that imports the app's own `/_framework/dotnet.js`, starts the runtime
   with `dotnet.create()` and calls the export through `getAssemblyExports`. It downloads nothing new: the runtime and the
   assemblies are the files the page already loaded, from the browser's cache.
4. `csv-worker-client.js` starts one worker per page and keeps a promise per request; `CsvWorker` (C#) calls it through
   JS interop. If the worker cannot start or fails, the same check runs in the page, so the import never depends on it.
5. `CsvPanel` shows "Checking the file in the background…" with a progress bar, then the findings by line; a file the
   server could not read (an unclosed quote) or would refuse (too many rows) is not sent. The server's dry run stays the
   authority on the content.

**Why .NET and not a plain JS worker:** the rules are C#, tested with the client's other tests, and the worker reuses the
cached runtime; a JS copy of the parser would be a second implementation to keep in step with `CsvFile` on the server.
The CSP needs no change: the worker's scripts come from the same origin (`script-src 'self' 'wasm-unsafe-eval'`).

**Measured** (the published client served statically, Chrome via Playwright, 11 December 2026): a file of 50,002 rows was
checked in **416 ms** including the runtime's start in the worker, while a 10 ms timer on the page ticked 41 times: the UI
thread stayed free. Tests: `CsvCheckTests` (the rules, the panel holding back an unreadable file, the local check before
the server's preview) and `MasterDataScenarioTest` (Playwright: the import's check ran "in a background worker").
