"""The UI design specification (Adaptive UI criterion, #604): docs/ui/UI_DESIGN_SPECIFICATION.html and .pdf.

    python tools/ui_spec.py            builds the HTML source and prints it to PDF with Chromium (Playwright)
    python tools/ui_spec.py --html     the HTML only

Built only from recorded material, never by hand:
  docs/ui/screenshots/  the production screenshots and their manifest (tools/ui_screenshots.py, ui-screenshots.yml);
  docs/ui/gallery/      the component states, sections, design tokens and icon SVGs from the live component gallery
                        (ComponentGalleryTest, the E2E job's ui-spec artifact);
  docs/ui/rubric.json   where each rubric item is shown, and whether it is met (kept with the evidence it names).
The palette's contrast ratios are computed here from the tokens. Needs: pip install playwright==1.65.2
"""

from __future__ import annotations

import argparse
import html
import json
import re
from datetime import datetime, timezone
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
UI = ROOT / "docs" / "ui"
SHOTS = UI / "screenshots"
GALLERY = UI / "gallery"
OUT_HTML = UI / "UI_DESIGN_SPECIFICATION.html"
OUT_PDF = UI / "UI_DESIGN_SPECIFICATION.pdf"

# MudBlazor's breakpoints (MudBlazor.Breakpoint) and what SmartSpare's layout does at each, as the screenshots show it.
BREAKPOINTS = [
    ("xs", "0–599 px", "Phone portrait", "One column (MudItem xs=12). The menu is a drawer over the content, opened from the app bar's menu button."),
    ("sm", "600–959 px", "Phone landscape, tablet portrait", "Two columns where a screen sets sm=6 (forms, filters). Drawer over the content."),
    ("md", "960–1279 px", "Tablet landscape, small laptop", "The drawer stays open beside the content (responsive drawer from md up); cards in two or three columns."),
    ("lg", "1280–1919 px", "Desktop", "Content in a container of at most 1280 px (MaxWidth.Large), centred; drawer beside it."),
    ("xl", "1920–2559 px", "Large desktop", "As lg: the container keeps the line length readable; the margins grow."),
    ("xxl", "2560 px and wider", "4K, ultrawide", "As lg; text and controls keep their size, nothing stretches across the whole screen."),
]

SPACING = [(n, f"{n * 4} px", f"{n * 0.25:g} rem") for n in (1, 2, 3, 4, 6, 8, 12, 16)]

STATE_ORDER = ["default", "hover", "focus", "active", "current", "filled", "open", "disabled", "error", "loading"]
COMPONENTS = [
    ("button-primary", "Button, filled (primary action)", "MudButton Variant.Filled Color.Primary"),
    ("button-secondary", "Button, outlined (secondary action)", "MudButton Variant.Outlined"),
    ("button-text", "Button, text (tertiary action)", "MudButton Variant.Text"),
    ("button-danger", "Button, destructive", "MudButton Color.Error"),
    ("icon-button", "Icon button (app bar)", "MudIconButton"),
    ("text-field", "Text field", "MudTextField Variant.Outlined"),
    ("select", "Select", "MudSelect"),
    ("checkbox", "Checkbox", "MudCheckBox"),
    ("switch", "Switch", "MudSwitch"),
    ("nav-link", "Navigation link", "MudNavLink"),
]
SECTIONS = [
    ("status", "Status chips", "StatusChip (SmartSpare.Web.Shared): colour, icon and text together, never colour alone."),
    ("feedback", "Messages", "MudAlert in the four severities the screens use."),
    ("loading", "Loading", "MudSkeleton while a screen loads its data; MudProgressLinear and MudProgressCircular while it works."),
    ("navigation", "Navigation", "MudNavMenu of the drawer (current, default, disabled) and MudTabs of a module's screens."),
    ("card", "Card and table", "The recommendation card pattern (MudCard) and a dense table (MudSimpleTable)."),
]

SCREEN_NOTES = {
    "sign-in": "A single card of at most 444 px (MaxWidth.ExtraSmall), centred; full width on the phone. No navigation before sign-in.",
    "home": "The areas the user's position grants, as cards: one column on the phone, two on the tablet, three on the desktop.",
    "recommendations": "Filters wrap onto as many lines as the width needs; cards one per row on the phone, two from md, three from lg; 24 at a time, then \"Show more\".",
    "stock": "The search on top; the table scrolls inside its own frame when its columns are wider than the screen, the page itself never scrolls sideways.",
    "purchase-order": "Lines and timeline side by side from md (8 + 4 columns), stacked below it; the status chip stays next to the number.",
    "kpi-dashboard": "KPI cards one per row on the phone, two on the tablet, up to five on the desktop.",
    "audit-ledger": "Filters above the table; on narrow screens the filters stack and the table scrolls inside its frame.",
    "navigation-open": "Below md the menu is a drawer over the content with a dimmed backdrop; a tap outside or on a link closes it.",
    "validation-errors": "Errors under each field, in the error colour and in words; the first field keeps the focus.",
}

NAVIGATION = [
    ("Phone (xs, sm)", "App bar with the menu button at the top left, the title, the text size menu, the theme switch and the account menu. The menu is a drawer over the content (temporary), closed by default; each link is at least 44 px high."),
    ("Phone portrait", "A bottom navigation bar holds home and the first four areas the user may open, within thumb reach, each place at least 44 px; the device profile (DeviceService: matchMedia, devicePixelRatio) shows it only for a phone in portrait, and the drawer still lists every area."),
    ("Tablet portrait (sm)", "As the phone: the drawer opens over the content, so the screen keeps its full width for tables and forms."),
    ("Tablet landscape, desktop (md and up)", "The drawer is open beside the content (responsive drawer) and can be closed with the menu button; the app bar stays at the top."),
    ("200 % zoom", "The CSS viewport halves, so the layout takes the phone or tablet form: the drawer goes over the content and nothing scrolls sideways."),
]


def esc(value: object) -> str:
    return html.escape(str(value), quote=True)


def luminance(hex_colour: str) -> float:
    r, g, b = (int(hex_colour[i:i + 2], 16) / 255 for i in (1, 3, 5))
    channel = lambda c: c / 12.92 if c <= 0.03928 else ((c + 0.055) / 1.055) ** 2.4  # noqa: E731
    return 0.2126 * channel(r) + 0.7152 * channel(g) + 0.0722 * channel(b)


def contrast(a: str, b: str) -> float:
    la, lb = luminance(a), luminance(b)
    return (max(la, lb) + 0.05) / (min(la, lb) + 0.05)


def to_hex(value: str, over: str = "#FFFFFF") -> str | None:
    """A CSS colour as #RRGGBB; a translucent colour is composited over the given background, as the eye sees it."""
    value = value.strip()
    if re.fullmatch(r"#[0-9a-fA-F]{6}", value):
        return value.upper()
    if re.fullmatch(r"#[0-9a-fA-F]{8}", value):
        parts = [int(value[i:i + 2], 16) for i in (1, 3, 5)] + [int(value[7:9], 16) / 255]
    elif m := re.fullmatch(r"rgba?\(([^)]+)\)", value):
        parts = [float(p) for p in re.split(r"[\s,/]+", m.group(1)) if p]
    else:
        return None
    alpha = parts[3] if len(parts) > 3 else 1.0
    base = [int(over[i:i + 2], 16) for i in (1, 3, 5)]
    return "#" + "".join(f"{round(c * alpha + b * (1 - alpha)):02X}" for c, b in zip(parts[:3], base))


def img(path: Path, alt: str, cls: str = "") -> str:
    if not path.exists():
        return f'<div class="missing">not recorded: {esc(path.name)}</div>'
    return f'<img class="{cls}" src="{esc(path.relative_to(UI).as_posix())}" alt="{esc(alt)}">'


def palette_section(tokens: dict) -> str:
    rows = []
    names = [("primary", "Primary"), ("secondary", "Secondary"), ("info", "Info"), ("success", "Success"), ("warning", "Warning"),
             ("error", "Error"), ("text-primary", "Text, primary"), ("text-secondary", "Text, secondary"),
             ("background", "Background"), ("surface", "Surface"), ("appbar-background", "App bar"),
             ("drawer-background", "Drawer"), ("lines-default", "Lines")]
    for theme in ("light", "dark"):
        variables = tokens[theme]["variables"]
        background = to_hex(variables.get("--mud-palette-background", "#FFFFFF")) or "#FFFFFF"
        surface = to_hex(variables.get("--mud-palette-surface", background)) or background
        cells = []
        for key, label in names:
            value = to_hex(variables.get(f"--mud-palette-{key}", ""), background)
            if not value:
                continue
            on = to_hex(variables.get(f"--mud-palette-{key}-text", "")) or (
                to_hex(variables.get("--mud-palette-text-primary", "#000000")) if key in ("background", "surface", "drawer-background", "lines-default") else None)
            note = ""
            if key.startswith("text"):
                note = f"{contrast(value, background):.1f}:1 on background, {contrast(value, surface):.1f}:1 on surface"
            elif key == "lines-default":
                note = f"borders and dividers (non-text, {contrast(value, background):.1f}:1 on background)"
                on = None
            elif key in ("background", "surface", "drawer-background"):
                note = f"text on it {contrast(on, value):.1f}:1" if on else ""
            else:
                text = to_hex(variables.get(f"--mud-palette-{key}-text", "")) or ("#FFFFFF" if theme == "light" else "#0A0A0A")
                note = f"its text {text} {contrast(text, value):.1f}:1; as text on background {contrast(value, background):.1f}:1"
            fg = on or ("#FFFFFF" if luminance(value) < 0.4 else "#000000")
            cells.append(f'<div class="swatch"><div class="chip" style="background:{value};color:{fg}">Aa</div>'
                         f'<div><b>{esc(label)}</b><br><code>{value}</code><br><span class="small">{esc(note)}</span></div></div>')
        rows.append(f'<h3>{theme.capitalize()} theme</h3><div class="swatches">{"".join(cells)}</div>')
    return "".join(rows)


def typography_section(tokens: dict) -> str:
    light = tokens["light"]
    rows = []
    for t in light["typography"]:
        size_px = float(t["size"].rstrip("px"))
        rem = size_px / float(light["rootFontSize"].rstrip("px"))
        rows.append(f'<tr><td><code>{esc(t["name"])}</code></td><td>{size_px:g} px = {rem:.3g} rem</td><td>{esc(t["weight"])}</td>'
                    f'<td>{esc(t["lineHeight"])}</td><td>{esc(t["letterSpacing"])}</td><td>{esc(t["transform"])}</td>'
                    f'<td style="font-size:{size_px * 0.75:g}px;font-weight:{esc(t["weight"])};text-transform:{esc(t["transform"])}">Spare parts</td></tr>')
    family = light["typography"][0]["family"] if light["typography"] else ""
    return (f'<p>Font family (system fonts, no download): <code>{esc(family)}</code>. Root size {esc(light["rootFontSize"])}; every size is '
            'set in rem by the theme, so it follows the browser\'s text size and zoom. Same scale on every device.</p>'
            '<table><tr><th>Style</th><th>Size</th><th>Weight</th><th>Line height</th><th>Letter spacing</th><th>Case</th><th>Sample (75 %)</th></tr>'
            + "".join(rows) + "</table>")


def elevation_section(tokens: dict) -> str:
    variables = tokens["light"]["variables"]
    boxes = []
    for level in (0, 1, 2, 4, 8, 12, 24):
        shadow = variables.get(f"--mud-elevation-{level}")
        if shadow is None:
            continue
        boxes.append(f'<div class="elevation" style="box-shadow:{esc(shadow)}">Elevation {level}</div>')
    radius = variables.get("--mud-default-borderradius", "4px")
    return (f'<p>Shadows from the theme (<code>--mud-elevation-N</code>); corner radius <code>{esc(radius)}</code>. '
            'The app bar uses 1, the drawer 2, menus and dialogs 8 and more; cards are outlined (0).</p>'
            f'<div class="elevations">{"".join(boxes)}</div>')


def icons_section(tokens: dict) -> str:
    cells = [f'<div class="icon">{icon["svg"]}<span>{esc(icon["name"])}</span></div>' for icon in tokens["light"]["icons"]]
    return ('<p>Material icons, drawn as inline SVG (vector, 24-unit view box): they scale without loss at any pixel density and take '
            'the current text colour, so they follow the theme.</p>' f'<div class="icons">{"".join(cells)}</div>')


def components_section() -> str:
    parts = []
    for name, title, source in COMPONENTS:
        for theme in ("light", "dark"):
            cells = []
            for state in STATE_ORDER:
                path = GALLERY / f"{name}-{state}-{theme}.png"
                if path.exists():
                    cells.append(f'<figure>{img(path, f"{title}, {state}")}<figcaption>{esc(state.capitalize())}</figcaption></figure>')
            if state_note := ("" if cells else "not recorded"):
                cells.append(state_note)
            parts.append(f'<div class="component"><h3>{esc(title)} <span class="small">· {esc(theme)} · <code>{esc(source)}</code></span></h3>'
                         f'<div class="states">{"".join(cells)}</div></div>')
    for key, title, note in SECTIONS:
        parts.append(f'<div class="component"><h3>{esc(title)}</h3><p class="small">{esc(note)}</p><div class="pair">'
                     f'<figure>{img(GALLERY / f"section-{key}-light.png", f"{title}, light")}<figcaption>Light</figcaption></figure>'
                     f'<figure>{img(GALLERY / f"section-{key}-dark.png", f"{title}, dark")}<figcaption>Dark</figcaption></figure></div></div>')
    return "".join(parts)


def shot(manifest: dict, device: str, name: str, orientation: str, theme: str) -> dict | None:
    for s in manifest["shots"]:
        if s["device"] == device and s["name"] == name and s["orientation"] == orientation and s["theme"] == theme:
            return s
    return None


def figure(s: dict | None, caption: str, cls: str) -> str:
    if s is None:
        return f'<figure class="{cls}"><div class="missing">not taken</div><figcaption>{esc(caption)}</figcaption></figure>'
    return (f'<figure class="{cls}">{img(SHOTS / s["file"], caption)}<figcaption>{esc(caption)} · {esc(s["css"])} CSS px ×{s["scale"]:g} '
            f'= {esc(s["pixels"])} px</figcaption></figure>')


def screens_section(manifest: dict) -> str:
    seen: dict[str, dict] = {}
    for s in manifest["shots"]:
        seen.setdefault(s["name"], s)
    parts = []
    for name, first in seen.items():
        variants = [
            figure(shot(manifest, "phone", name, "portrait", "light"), "Phone", "phone"),
            figure(shot(manifest, "tablet", name, "portrait", "light"), "Tablet", "tablet"),
            figure(shot(manifest, "desktop", name, "landscape", "light")
                   or shot(manifest, "tablet", name, "landscape", "light"), "Desktop" if name != "navigation-open" else "Tablet landscape", "desktop"),
        ]
        parts.append(f'<section class="screen"><h3>{esc(first["screen"])} · {esc(first["title"])}</h3>'
                     f'<p class="small">Path <code>{esc(first["path"])}</code>, signed in as {esc(first["user"])}. {esc(SCREEN_NOTES.get(name, ""))}</p>'
                     f'<div class="devices">{"".join(variants)}</div></section>')
    return "".join(parts)


def variants_section(manifest: dict) -> str:
    rows = []
    for name in ("recommendations", "purchase-order"):
        rows.append('<div class="devices">'
                    + figure(shot(manifest, "phone", name, "landscape", "light"), "Phone landscape", "wide")
                    + figure(shot(manifest, "tablet", name, "landscape", "light"), "Tablet landscape", "wide") + "</div>")
        rows.append('<div class="devices">'
                    + figure(shot(manifest, "phone", name, "portrait", "dark"), "Phone, dark", "phone")
                    + figure(shot(manifest, "tablet", name, "portrait", "dark"), "Tablet, dark", "tablet")
                    + figure(shot(manifest, "desktop", name, "landscape", "dark"), "Desktop, dark", "desktop") + "</div>")
        rows.append('<div class="devices">'
                    + figure(shot(manifest, "large-screen", name, "landscape", "light"), "2560 × 1440 (large screen)", "wide")
                    + figure(shot(manifest, "desktop-zoom-200", name, "landscape", "light"), "Desktop at 200 % zoom", "wide") + "</div>")
    rows.append('<p class="small">On wider screens the content keeps its readable width of at most 1280 px (MaxWidth.Large) beside the docked drawer.</p>'
                '<div class="devices">'
                + figure(shot(manifest, "ultrawide", "recommendations", "landscape", "light"), "Ultrawide 3440 × 1440", "wide")
                + figure(shot(manifest, "4k", "recommendations", "landscape", "light"), "4K 3840 × 2160", "wide") + "</div>")
    return "".join(rows)


def foldables_section(manifest: dict) -> str:
    rows = []
    for name in ("recommendations", "navigation-open"):
        rows.append('<div class="devices fold">'
                    + figure(shot(manifest, "fold-folded", name, "portrait", "light"), "Galaxy Z Fold5 folded", "phone")
                    + figure(shot(manifest, "fold-unfolded", name, "portrait", "light"), "Galaxy Z Fold5 unfolded", "tablet")
                    + figure(shot(manifest, "surface-duo", name, "portrait", "light"), "Surface Duo, one screen", "phone")
                    + figure(shot(manifest, "surface-duo-spanned", name, "spanned", "light"), "Surface Duo, spanned", "desktop")
                    + "</div>")
    return "".join(rows)


def rubric_section(rubric: dict) -> str:
    parts = []
    for group in rubric["groups"]:
        rows = "".join(f'<tr class="{esc(i["status"])}"><td>{esc(i["item"])}</td><td><b>{esc(i["status"].replace("-", " "))}</b></td>'
                       f'<td>{esc(i["where"])}</td></tr>' for i in group["items"])
        parts.append(f'<h3>{esc(group["title"])}</h3><table class="rubric"><tr><th>Rubric item</th><th>Status</th><th>Where it is shown</th></tr>{rows}</table>')
    return "".join(parts)


CSS = """
@page { size: A4 landscape; margin: 12mm 12mm 14mm 12mm; }
body { font-family: system-ui, "Segoe UI", Roboto, Arial, sans-serif; color: #1A1A1A; font-size: 10.5pt; line-height: 1.4; }
h1 { font-size: 26pt; margin: 0 0 6pt; color: #0D47A1; } h2 { font-size: 17pt; color: #0D47A1; border-bottom: 2px solid #0D47A1;
padding-bottom: 3pt; break-before: page; margin-top: 0; } h3 { font-size: 12pt; margin: 10pt 0 4pt; }
.cover { height: 170mm; display: flex; flex-direction: column; justify-content: center; } .cover p { font-size: 12pt; max-width: 200mm; }
code { font-family: Consolas, "Courier New", monospace; font-size: 9pt; background: #F1F4F9; padding: 0 2pt; border-radius: 2px; }
.small { font-size: 8.5pt; color: #4A4A4A; } table { border-collapse: collapse; width: 100%; margin: 4pt 0 8pt; }
th, td { border: 1px solid #C9D1DC; padding: 3pt 5pt; text-align: left; vertical-align: top; font-size: 9pt; } th { background: #E8EEF7; }
tr.met td:nth-child(2) { color: #1B5E20; } tr.partly-met td:nth-child(2) { color: #7A4100; } tr.not-met td:nth-child(2) { color: #B71C1C; }
.swatches { display: grid; grid-template-columns: repeat(4, 1fr); gap: 6pt; } .swatch { display: flex; gap: 6pt; align-items: center;
border: 1px solid #DDE3EB; border-radius: 4px; padding: 4pt; break-inside: avoid; } .chip { width: 34pt; height: 34pt; border-radius: 4px;
display: flex; align-items: center; justify-content: center; font-weight: 600; border: 1px solid #0002; flex: none; }
.elevations { display: flex; gap: 14pt; flex-wrap: wrap; padding: 8pt; } .elevation { width: 80pt; height: 50pt; border-radius: 4px;
background: #fff; display: flex; align-items: center; justify-content: center; font-size: 8.5pt; }
.icons { display: grid; grid-template-columns: repeat(9, 1fr); gap: 8pt; } .icon { display: flex; flex-direction: column; align-items: center;
font-size: 8pt; } .icon svg { width: 28pt; height: 28pt; fill: #1A1A1A; }
.component { break-inside: avoid; margin-bottom: 8pt; } .states { display: flex; flex-wrap: wrap; gap: 8pt; align-items: flex-end; }
.states figure img { max-height: 46pt; max-width: 120pt; } figure { margin: 0; text-align: center; break-inside: avoid; }
figcaption { font-size: 8pt; color: #4A4A4A; margin-top: 2pt; } .pair { display: flex; gap: 10pt; } .pair img { max-width: 128mm; max-height: 60mm; }
.screen { break-before: page; } .devices { display: flex; gap: 6pt; align-items: flex-start; justify-content: center; margin-bottom: 6pt; flex-wrap: nowrap; }
.devices img { border: 1px solid #C9D1DC; } .phone img, .tablet img, .desktop img { height: 95mm; width: auto; }
.devices.fold figure img { height: 70mm; } .devices.fold figure { max-width: 112mm; }
.wide img { width: 130mm; height: auto; } .missing { border: 1px dashed #B71C1C; color: #B71C1C; padding: 8pt; font-size: 8.5pt; }
.toc li { margin: 2pt 0; } .label { display: inline-block; background: #0D47A1; color: #fff; padding: 1pt 6pt; border-radius: 3px; font-size: 8.5pt; }
"""


def build() -> str:
    manifest = json.loads((SHOTS / "manifest.json").read_text(encoding="utf-8"))
    tokens = json.loads((GALLERY / "tokens.json").read_text(encoding="utf-8"))
    rubric = json.loads((UI / "rubric.json").read_text(encoding="utf-8"))
    version = manifest.get("version") or {}
    commit = str(version.get("commit", ""))[:7] if isinstance(version, dict) else ""
    built = datetime.now(timezone.utc).strftime("%d %B %Y")
    retaken = "".join(f" The screen <code>{esc(r['screen'])}</code> is not from production: taken {esc(r['taken'])} on {esc(r['source'])}."
                      for r in manifest.get("retaken", []))
    devices = "".join(f"<tr><td><code>{esc(d['folder'])}</code></td><td>{esc(d['label'])}</td></tr>" for d in manifest["devices"])
    breakpoints = "".join(f"<tr><td><code>{a}</code></td><td>{b}</td><td>{c}</td><td>{esc(d)}</td></tr>" for a, b, c, d in BREAKPOINTS)
    spacing = "".join(f"<tr><td><code>pa-{n} / ma-{n}</code></td><td>{px}</td><td>{rem}</td>"
                      f'<td><div style="height:8pt;width:{n * 4 * 0.75}pt;background:#0D47A1"></div></td></tr>' for n, px, rem in SPACING)
    navigation = "".join(f"<tr><td>{esc(a)}</td><td>{esc(b)}</td></tr>" for a, b in NAVIGATION)
    return f"""<!DOCTYPE html>
<html lang="en"><head><meta charset="utf-8"><title>SmartSpare UI design specification</title><style>{CSS}</style></head><body>
<div class="cover">
  <span class="label">Adaptive UI (Web/Mobile)</span>
  <h1>SmartSpare: UI design specification</h1>
  <p>Spare-parts demand forecasting and maintenance planning for agricultural machinery dealers. Blazor WebAssembly with MudBlazor,
  one responsive interface for phone, tablet and desktop.</p>
  <p>Every picture in this document is the real application: the screens are screenshots of production
  ({esc(manifest['base'])}, commit <code>{esc(commit)}</code>, {esc(manifest['taken'])}).{retaken} The components are the live components
  of the app's component gallery, and the tokens are read from the app's own theme. The document is generated by
  <code>tools/ui_spec.py</code>; it is not drawn by hand. Built {esc(built)}.</p>
  <p>Repository: https://github.com/sgorgun/SmartSpare · the application: {esc(manifest['base'])} (demo accounts in the README).</p>
</div>

<h2>Contents</h2>
<ol class="toc">
  <li>Rubric: where each requirement is shown</li><li>Devices and breakpoints</li><li>Design tokens: colour, typography, spacing, elevation, icons</li>
  <li>Component library and states</li><li>Main screens on phone, tablet and desktop</li><li>Navigation on each device</li>
  <li>Orientation, theme, large screen and zoom</li><li>Foldables</li>
</ol>

<h2>1. Rubric: where each requirement is shown</h2>
{rubric_section(rubric)}

<h2>2. Devices and breakpoints</h2>
<p>The screenshots are taken at the device's CSS viewport and its device scale factor, so each picture has the device's physical resolution.</p>
<table><tr><th>Folder</th><th>Device</th></tr>{devices}</table>
<h3>Breakpoints and the responsive grid</h3>
<p>Layouts use MudBlazor's 12-column grid (<code>MudGrid</code>, <code>MudItem xs/sm/md/lg</code>) and flex rows that wrap; sizes are in rem,
percentages and the grid's fractions, so blocks scale with the width. The page never scrolls sideways; a wide table scrolls inside its frame.</p>
<table><tr><th>Breakpoint</th><th>Width</th><th>Typical device</th><th>What the layout does</th></tr>{breakpoints}</table>

<h2>3. Design tokens</h2>
<h3>Colour palette</h3>
<p>From <code>SmartSpareTheme</code> (src/Web/SmartSpare.Web.Client/Layout/SmartSpareTheme.cs), as MudBlazor writes it into the page. Ratios computed per WCAG 2.1.</p>
{palette_section(tokens)}
<h3>Typography</h3>
{typography_section(tokens)}
<h3>Spacing</h3>
<p>MudBlazor's spacing scale of 4 px steps (<code>pa-N</code>, <code>ma-N</code>, <code>gap</code>), the same on every device. Page-specific gaps are written in rem.</p>
<table><tr><th>Class</th><th>px</th><th>rem (16 px root)</th><th></th></tr>{spacing}</table>
<h3>Elevation</h3>
{elevation_section(tokens)}
<h3>Icons</h3>
{icons_section(tokens)}

<h2>4. Component library and states</h2>
<p>Each interactive component in its states, captured on the live component in the app's component gallery (<code>/admin/components</code>,
administrators only): default, hover, focus by keyboard (the focus ring is the primary colour, 3 px), active while pressed, and the disabled,
error, filled, open and loading states. A state that does not apply to a component is left out.</p>
{components_section()}

<h2>5. Main screens on phone, tablet and desktop</h2>
<p>Each main screen in three variants, light theme: phone 390 × 844 at ×3, tablet 820 × 1180 at ×2, desktop 1440 × 900 at ×2.
The note under each title says how the layout changes with the width.</p>
{screens_section(manifest)}

<h2>6. Navigation on each device</h2>
<table><tr><th>Device</th><th>Navigation</th></tr>{navigation}</table>
<div class="devices">
{figure(shot(manifest, "phone", "navigation-open", "portrait", "light"), "Phone, menu open", "phone")}
{figure(shot(manifest, "tablet", "navigation-open", "portrait", "light"), "Tablet portrait, menu open", "tablet")}
{figure(shot(manifest, "desktop", "home", "landscape", "light"), "Desktop, drawer beside the content", "desktop")}
</div>

<h2>7. Orientation, theme, large screen and zoom</h2>
<p>The same screens turned to landscape, in the dark theme, on a 2560 × 1440 screen and at browser zoom 200 %.</p>
{variants_section(manifest)}

<h2>8. Foldables</h2>
<p>A foldable is a width like any other to the layout: the Galaxy Z Fold5 folded is a narrow phone (344 px, below sm: the phone layout
with the bottom navigation), unfolded a small tablet (690 px, sm: two columns, the drawer over the content); the Surface Duo's single
screen is a phone too (540 px, below sm) and both screens spanned are md (1114 px, the drawer beside the content). Spanned, the layout is hinge-aware:
when the browser reports two viewport segments, the drawer fills the left screen and the content the right one, so nothing sits on
the 34 px hinge; the spanned shots are taken with the hinge emulated. The same adaptive checks run on all four (AdaptiveUiTest).</p>
{foldables_section(manifest)}
</body></html>
"""


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--html", action="store_true", help="write the HTML source only")
    args = parser.parse_args()
    OUT_HTML.write_text(build(), encoding="utf-8", newline="\n")
    print(f"wrote {OUT_HTML.relative_to(ROOT)}")
    if args.html:
        return 0
    from playwright.sync_api import sync_playwright

    with sync_playwright() as playwright:
        browser = playwright.chromium.launch()
        page = browser.new_page()
        page.goto(OUT_HTML.as_uri(), wait_until="load")
        page.pdf(path=str(OUT_PDF), format="A4", landscape=True, print_background=True, display_header_footer=True,
                 header_template="<span></span>",
                 footer_template='<div style="font-size:7pt;width:100%;text-align:center;color:#4A4A4A">SmartSpare UI design specification · '
                                 'page <span class="pageNumber"></span> of <span class="totalPages"></span></div>',
                 margin={"top": "12mm", "bottom": "14mm", "left": "12mm", "right": "12mm"})
        browser.close()
    print(f"wrote {OUT_PDF.relative_to(ROOT)}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
