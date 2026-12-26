"""High-resolution screenshots of the main screens on phone, tablet and desktop (the Adaptive UI criterion, docs/ui).

    DEMO_USER_PASSWORD=... python tools/ui_screenshots.py <base-url> [--out DIR] [--only SCREEN --source TEXT]

Run by ui-screenshots.yml against production. It signs in through POST /bff/login, once per demo user, and keeps the
session cookie in memory only: the password comes from the environment and never reaches the output, the PNGs or the
manifest. Before the first shot it wakes the services (GET /warmup), and before every shot it waits until the page is
interactive, the network is quiet and no skeleton, progress bar or "Starting the service" banner is left, so no shot
shows a cold start. Nothing on the page is hidden or masked (the demo data holds no personal data).

Devices are Playwright browser contexts with the real CSS viewport and device scale factor, so the PNG has the device's
physical resolution: a 390 x 844 phone at x3 gives 1170 x 2532 pixels. Browser zoom 200 % on the 1440 x 900 desktop is
what Chrome does when zooming: half the CSS viewport (720 x 450) at twice the device scale factor (x4). Each theme is the
system preference (prefers-color-scheme) with no stored choice, which is what the app follows until the user picks one.

--only takes one screen again (by name, e.g. kpi-dashboard) and replaces its shots in the set already in <out>, for a pull
request that changes that screen before it is deployed; --source says in words which build was shown, and the manifest and
the index repeat it. The next full run on production replaces them.

Writes <out>/<device>/<NN-screen>-<orientation>-<theme>.png, <out>/manifest.json and <out>/README.md (the index).
Needs: pip install playwright==1.65.2 && python -m playwright install --with-deps chromium
"""

from __future__ import annotations

import argparse
import base64
import json
import os
import sys
import time
from dataclasses import dataclass, field
from datetime import datetime, timezone
from pathlib import Path

from playwright.sync_api import Browser, BrowserContext, CDPSession, Page, sync_playwright

# The brand manager of the demo script (DEMO_SCRIPT.md step 1 and 4). A screen the brand manager's position does not
# grant is taken as the demo user the script uses there, and the index says so.
MAIN_USER = "tomas.radzevicius"


@dataclass(frozen=True)
class Device:
    folder: str
    label: str
    width: int
    height: int
    scale: float
    mobile: bool
    orientations: tuple[str, ...]
    # Only these screens (by name); None for every screen. The foldables show the screens whose layout changes most.
    screens: tuple[str, ...] | None = None
    # A dual-screen device spanned: the hinge's left edge and width in CSS px, emulated as the browser reports it (two
    # viewport segments), so the page lays out around it as on the device (app.css, AdaptiveUiTest).
    hinge: tuple[int, int] | None = None


FOLDABLE_SCREENS = ("home", "recommendations", "stock", "navigation-open")
WIDE_SCREENS = ("home", "recommendations", "stock")

DEVICES = [
    Device("phone", "Phone 390 x 844 CSS px at x3", 390, 844, 3, True, ("portrait", "landscape")),
    Device("tablet", "Tablet 820 x 1180 CSS px at x2", 820, 1180, 2, True, ("portrait", "landscape")),
    Device("desktop", "Desktop 1440 x 900 CSS px at x2", 1440, 900, 2, False, ("landscape",)),
    Device("large-screen", "Large screen 2560 x 1440 CSS px at x1", 2560, 1440, 1, False, ("landscape",)),
    Device("ultrawide", "Ultrawide 3440 x 1440 CSS px at x1", 3440, 1440, 1, False, ("landscape",), WIDE_SCREENS),
    Device("4k", "4K 3840 x 2160 CSS px at x1", 3840, 2160, 1, False, ("landscape",), WIDE_SCREENS),
    Device("desktop-zoom-200", "Desktop 1440 x 900 at browser zoom 200 % (720 x 450 CSS px at x4)", 720, 450, 4, False,
           ("landscape",)),
    # Foldables (#604): the Galaxy Z Fold5's cover screen (904 x 2316 px) and main screen (1812 x 2176 px) at its x2.625,
    # and the Surface Duo's single screen (1350 x 1800 px) and both screens spanned (2784 x 1800 px: two 540 px screens
    # either side of a 34 px hinge, emulated) at x2.5.
    Device("fold-folded", "Galaxy Z Fold5 folded, 344 x 882 CSS px at x2.625", 344, 882, 2.625, True, ("portrait",), FOLDABLE_SCREENS),
    Device("fold-unfolded", "Galaxy Z Fold5 unfolded, 690 x 829 CSS px at x2.625", 690, 829, 2.625, True, ("portrait",), FOLDABLE_SCREENS),
    Device("surface-duo", "Surface Duo, one screen, 540 x 720 CSS px at x2.5", 540, 720, 2.5, True, ("portrait",), FOLDABLE_SCREENS),
    Device("surface-duo-spanned", "Surface Duo, both screens spanned, 1114 x 720 CSS px at x2.5, the hinge at 540-574 px",
           1114, 720, 2.5, True, ("spanned",), FOLDABLE_SCREENS, hinge=(540, 34)),
]
THEMES = ("light", "dark")


@dataclass
class Screen:
    number: str
    name: str
    title: str
    path: str
    user: str | None = MAIN_USER
    # The API call that proves the user may open the screen; on 403 the fallback user takes it.
    probe: str | None = None
    fallback: str | None = None
    action: str | None = None  # a named preparation: filters, the menu, a validation attempt
    phone_and_tablet_only: bool = False
    taken_as: dict[str, str] = field(default_factory=dict)


SCREENS = [
    Screen("01", "sign-in", "Sign-in", "/login", user=None),
    Screen("02", "home", "Home", "/"),
    Screen("03", "recommendations", "Recommendations, the CP-4821 card", "/forecasting/recommendations",
           probe="/api/v1/forecasting/recommendations?take=1", fallback="ignas.zukauskas", action="cp4821"),
    Screen("04", "stock", "Inventory, stock overview", "/inventory/stock", probe="/api/v1/inventory/stock?search=CP-4821",
           fallback="egle.stankeviciute", action="stock-search"),
    Screen("05", "purchase-order", "A purchase order", "/procurement/orders/{order}",
           probe="/api/v1/procurement/purchase-orders", fallback="ignas.zukauskas"),
    Screen("06", "kpi-dashboard", "KPI dashboard", "/reporting", probe="/api/v1/reporting/kpis", fallback="vida.mockute"),
    Screen("07", "audit-ledger", "Audit ledger", "/reporting/audit", probe="/api/v1/reporting/audit?limit=1",
           fallback="vida.mockute"),
    Screen("08", "navigation-open", "Main navigation open", "/", action="menu", phone_and_tablet_only=True),
    Screen("09", "validation-errors", "Sign-in form with validation errors", "/login", user=None, action="validate"),
]

QUIET_SELECTORS = ".mud-skeleton, .mud-progress-linear, .mud-progress-circular"


def log(message: str) -> None:
    print(message, flush=True)


def wake(browser: Browser, base: str) -> None:
    """GET /warmup until every service answers ready (it calls each service's readiness endpoint)."""
    context = browser.new_context(base_url=base)
    try:
        for attempt in range(1, 7):
            response = context.request.get("/warmup", timeout=180_000, fail_on_status_code=False)
            log(f"warm-up attempt {attempt}: {response.status}")
            if response.ok:
                return
            time.sleep(10)
        raise SystemExit("the services did not wake")
    finally:
        context.close()


def sign_in(browser: Browser, base: str, user: str, password: str) -> dict:
    """The session as storage state (cookies only), from POST /bff/login with the antiforgery token."""
    context = browser.new_context(base_url=base)
    try:
        context.request.get("/", timeout=120_000)
        token = context.request.get("/bff/antiforgery", timeout=120_000).json()["requestToken"]
        response = context.request.post(
            "/bff/login", timeout=120_000, fail_on_status_code=False,
            headers={"X-XSRF-TOKEN": token, "Content-Type": "application/json"},
            data=json.dumps({"userName": user, "password": password, "rememberMe": False}))
        if response.status != 204:
            raise SystemExit(f"sign-in as {user} answered {response.status}")
        return context.storage_state()
    finally:
        context.close()


def api_status(browser: Browser, base: str, state: dict, path: str) -> tuple[int, object | None]:
    context = browser.new_context(base_url=base, storage_state=state)
    try:
        response = context.request.get(path, timeout=120_000, fail_on_status_code=False)
        body = None
        if response.ok and "json" in response.headers.get("content-type", ""):
            body = response.json()
        return response.status, body
    finally:
        context.close()


def first_order_id(body: object) -> int:
    items = body.get("items", body) if isinstance(body, dict) else body
    if not items:
        raise SystemExit("no purchase order to show")
    return int(items[0]["id"])


def settle(page: Page) -> None:
    """Interactive, network quiet, no skeleton or progress indicator, no service banner; then fonts and animations."""
    page.wait_for_load_state("networkidle", timeout=90_000)
    page.wait_for_function(
        """([quiet]) => {
            const layout = document.querySelector('[data-interactive]');
            if (layout && layout.getAttribute('data-interactive') !== 'true') return false;
            const visible = [...document.querySelectorAll(quiet)].some(e => e.offsetParent !== null);
            const banner = document.body.innerText.includes('Starting the service');
            return !visible && !banner;
        }""",
        arg=[QUIET_SELECTORS], timeout=90_000, polling=250)
    page.evaluate("document.fonts.ready")
    page.wait_for_timeout(800)


def at_rest(page: Page) -> None:
    """After typing into filters: no focus ring left behind, the page and every table scrolled back to their start."""
    page.evaluate("""() => {
        document.activeElement?.blur();
        window.scrollTo(0, 0);
        document.querySelectorAll('.mud-table-container').forEach(e => { e.scrollLeft = 0; });
    }""")
    page.wait_for_timeout(300)


def prepare(page: Page, screen: Screen, device: Device) -> None:
    if screen.action == "cp4821":
        # As the reviewer finds it (DEMO_SCRIPT.md step 4): status Accepted, kind Transfer, hub PNV, part CP-4821.
        for testid, option in (("recommendation-status", "Accepted"), ("recommendation-kind", "Transfer")):
            page.locator(f"[data-testid={testid}]").click()
            page.locator(".mud-popover-open .mud-list-item").get_by_text(option, exact=True).click()
            settle(page)
        page.locator("[data-testid=recommendation-hub] input, input[data-testid=recommendation-hub]").first.fill("PNV")
        page.locator("[data-testid=recommendation-search] input, input[data-testid=recommendation-search]").first.fill("CP-4821")
        # The filter applies while typing (#662); Tab would open the supplier picker over the card.
        settle(page)
        page.wait_for_selector("[data-testid^=recommendation-]:has-text('CP-4821')", timeout=60_000)
        at_rest(page)
    elif screen.action == "stock-search":
        page.locator("input[inputmode=search]").first.fill("CP-4821")
        # The search applies after its 400 ms debounce, as a user who stops typing sees it (no Tab: leaving the field
        # within the debounce does not apply it, #608); wait until every row is a CP-4821 row.
        page.wait_for_function(
            """() => {
                const rows = [...document.querySelectorAll('.mud-table-body tr')];
                return rows.length > 0 && rows.every(r => r.innerText.includes('CP-4821'));
            }""", timeout=60_000, polling=250)
        settle(page)
        at_rest(page)
    elif screen.action == "menu":
        menu = page.get_by_role("button", name="Menu")
        nav = page.locator(".mud-drawer .mud-nav-link").first
        if not nav.is_visible():
            menu.click()
        page.wait_for_selector(".mud-drawer .mud-nav-link", state="visible")
        page.wait_for_timeout(600)
    elif screen.action == "validate":
        page.get_by_role("button", name="Sign in").click()
        page.wait_for_selector(".mud-input-error, .mud-input-helper-text.mud-input-error", timeout=15_000)
        if device.mobile:
            # Focus the first field, as a tap does; the on-screen keyboard check is an end-to-end test (Adaptive UI).
            page.locator("input[autocomplete=username]").focus()
        page.wait_for_timeout(400)


SEGMENTS = "() => matchMedia('(horizontal-viewport-segments: 2)').matches ? (window.viewport?.segments?.length ?? 0) : 1"


def emulate_hinge(context: BrowserContext, page: Page, device: Device, width: int, height: int) -> CDPSession | None:
    """The device's hinge as a display feature of the DevTools protocol: the page sees two viewport segments.

    The session holds the override; the shot is captured through it (shoot)."""
    if device.hinge is None:
        return None
    offset, mask = device.hinge
    session = context.new_cdp_session(page)
    session.send("Emulation.setDeviceMetricsOverride", {
        "width": width, "height": height, "deviceScaleFactor": device.scale, "mobile": device.mobile,
        "displayFeature": {"orientation": "vertical", "offset": offset, "maskLength": mask}})
    return session


def require_hinge(page: Page, when: str) -> None:
    """A spanned shot claims the hinge, so the page must see it (two viewport segments) before and after the capture."""
    if page.evaluate(SEGMENTS) != 2:
        raise RuntimeError(f"the page does not see the hinge (two viewport segments) {when} the capture")


def shoot(context: BrowserContext, base: str, screen: Screen, path: str, device: Device, target: Path,
          width: int, height: int) -> None:
    page = context.new_page()
    try:
        session = emulate_hinge(context, page, device, width, height)
        page.goto(base + path, wait_until="domcontentloaded", timeout=120_000)
        settle(page)
        prepare(page, screen, device)
        target.parent.mkdir(parents=True, exist_ok=True)
        if session is None:
            page.screenshot(path=str(target), full_page=False, animations="disabled", caret="initial")
            return
        # page.screenshot() sets Playwright's own device metrics again, which drops the display feature: the page
        # falls back to one segment just before the capture (#622, the 12 December runs). The hinge shots are captured
        # through the session that holds the override instead, at the same physical resolution.
        require_hinge(page, "before")
        data = session.send("Page.captureScreenshot", {"format": "png", "captureBeyondViewport": False})["data"]
        require_hinge(page, "after")
        target.write_bytes(base64.b64decode(data))
    finally:
        page.close()


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("base")
    parser.add_argument("--out", default="TestResults/ui-screenshots")
    parser.add_argument("--only", choices=[s.name for s in SCREENS])
    parser.add_argument("--source", help="with --only: which build the shots show, in words")
    args = parser.parse_args()
    if bool(args.only) != bool(args.source):
        parser.error("--only and --source go together")
    base = args.base.rstrip("/")
    out = Path(args.out)
    if args.only:
        SCREENS[:] = [s for s in SCREENS if s.name == args.only]
    password = os.environ.get("DEMO_USER_PASSWORD", "")
    if not password:
        raise SystemExit("DEMO_USER_PASSWORD is not set")

    shots: list[dict] = []
    failures: list[str] = []
    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        wake(browser, base)
        sessions = {MAIN_USER: sign_in(browser, base, MAIN_USER, password)}
        version = api_status(browser, base, sessions[MAIN_USER], "/bff/version")[1]

        paths: dict[str, str] = {}
        for screen in SCREENS:
            path = screen.path
            if screen.user and screen.probe:
                status, body = api_status(browser, base, sessions[MAIN_USER], screen.probe)
                if status == 403 and screen.fallback:
                    log(f"{screen.name}: {MAIN_USER} is not granted this screen ({status}); taken as {screen.fallback}")
                    screen.user = screen.fallback
                    sessions.setdefault(screen.user, sign_in(browser, base, screen.user, password))
                    status, body = api_status(browser, base, sessions[screen.user], screen.probe)
                if status != 200:
                    raise SystemExit(f"{screen.name}: {screen.probe} answered {status}")
                if "{order}" in path:
                    path = path.replace("{order}", str(first_order_id(body)))
            paths[screen.name] = path

        for device in DEVICES:
            for orientation in device.orientations:
                width, height = (device.width, device.height) if orientation != "landscape" or not device.mobile \
                    else (device.height, device.width)
                for theme in THEMES:
                    contexts: dict[str | None, BrowserContext] = {}
                    try:
                        for screen in SCREENS:
                            if screen.phone_and_tablet_only and not device.mobile:
                                continue
                            if device.screens is not None and screen.name not in device.screens:
                                continue
                            if screen.user not in contexts:
                                contexts[screen.user] = browser.new_context(
                                    viewport={"width": width, "height": height}, device_scale_factor=device.scale,
                                    is_mobile=device.mobile, has_touch=device.mobile, color_scheme=theme,
                                    storage_state=sessions[screen.user] if screen.user else None, locale="en-GB")
                            name = f"{screen.number}-{screen.name}-{orientation}-{theme}.png"
                            target = out / device.folder / name
                            try:
                                shoot(contexts[screen.user], base, screen, paths[screen.name], device, target, width, height)
                                log(f"{device.folder}/{name}")
                                shots.append({"device": device.folder, "screen": screen.number, "name": screen.name,
                                              "title": screen.title, "orientation": orientation, "theme": theme,
                                              "file": f"{device.folder}/{name}", "user": screen.user or "signed out",
                                              "path": paths[screen.name], "css": f"{width}x{height}",
                                              "scale": device.scale, "pixels": f"{int(width * device.scale)}x{int(height * device.scale)}",
                                              **({"hinge": f"{device.hinge[0]}-{device.hinge[0] + device.hinge[1]}"} if device.hinge else {})})
                            except Exception as error:  # noqa: BLE001 - every failed shot is listed, the run fails at the end
                                failures.append(f"{device.folder}/{name}: {str(error).splitlines()[0]}")
                                log(f"FAILED {device.folder}/{name}: {str(error).splitlines()[0]}")
                    finally:
                        for context in contexts.values():
                            context.close()
        browser.close()

    manifest = {
        "base": base,
        "taken": datetime.now(timezone.utc).strftime("%Y-%m-%d %H:%M UTC"),
        "version": version,
        "devices": [{"folder": d.folder, "label": d.label} for d in DEVICES],
        "shots": shots,
        "failures": failures,
    }
    if args.only:
        manifest = merged(json.loads((out / "manifest.json").read_text(encoding="utf-8")), manifest, args.only, args.source)
    out.mkdir(parents=True, exist_ok=True)
    (out / "manifest.json").write_text(json.dumps(manifest, indent=2) + "\n", encoding="utf-8", newline="\n")
    (out / "README.md").write_text(index(manifest), encoding="utf-8", newline="\n")
    log(f"{len(shots)} screenshots, {len(failures)} failed")
    for failure in failures:
        log(f"  {failure}")
    return 1 if failures else 0


def merged(existing: dict, taken: dict, screen: str, source: str) -> dict:
    """The existing set with one screen's shots replaced in place, and a record of where the new ones come from."""
    new = {s["file"]: s for s in taken["shots"]}
    existing["shots"] = [new.get(s["file"], s) for s in existing["shots"]]
    existing["retaken"] = [r for r in existing.get("retaken", []) if r["screen"] != screen] + [
        {"screen": screen, "taken": taken["taken"], "source": source}]
    existing["failures"] = taken["failures"]
    return existing


def index(manifest: dict) -> str:
    version = manifest.get("version") or {}
    commit = version.get("commit", "unknown") if isinstance(version, dict) else "unknown"
    lines = [
        "# Screenshots of the main screens",
        "",
        "Generated by `tools/ui_screenshots.py` (workflow `ui-screenshots.yml`) against production; do not edit by hand.",
        f"Taken {manifest['taken']} on commit `{str(commit)[:7]}`. Each PNG has the device's physical resolution (CSS",
        "viewport times the device scale factor) and shows the viewport as the device does; nothing on the page is hidden.",
        "Each theme is the system preference (`prefers-color-scheme`), which the app follows until the user chooses.",
        "",
        "| Device | Viewport |",
        "|---|---|",
    ]
    lines += [f"| `{d['folder']}` | {d['label']} |" for d in manifest["devices"]]
    screens: dict[str, list[dict]] = {}
    for shot in manifest["shots"]:
        screens.setdefault(f"{shot['screen']} {shot['title']}", []).append(shot)
    retaken = {r["screen"]: r for r in manifest.get("retaken", [])}
    for title, shots in screens.items():
        users = sorted({s["user"] for s in shots})
        lines += ["", f"## {title}", "", f"Signed in as: {', '.join(users)}. Path: `{shots[0]['path']}`.", "",
                  *([f"Not production: taken {again['taken']} on {again['source']}.", ""] if (again := retaken.get(shots[0]["name"])) else []),
                  "| Device | Orientation | Light | Dark | Pixels |", "|---|---|---|---|---|"]
        keyed: dict[tuple[str, str], dict[str, dict]] = {}
        for shot in shots:
            keyed.setdefault((shot["device"], shot["orientation"]), {})[shot["theme"]] = shot
        for (device, orientation), themes in keyed.items():
            cells = [f"[{t}]({themes[t]['file']})" if t in themes else "-" for t in THEMES]
            pixels = next(iter(themes.values()))["pixels"]
            lines.append(f"| {device} | {orientation} | {cells[0]} | {cells[1]} | {pixels} |")
    if manifest["failures"]:
        lines += ["", "## Not taken", ""] + [f"- {f}" for f in manifest["failures"]]
    return "\n".join(lines) + "\n"


if __name__ == "__main__":
    sys.exit(main())
