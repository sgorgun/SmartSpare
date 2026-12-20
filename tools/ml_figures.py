"""The figures of docs/ml/ML_REPORT.md, drawn as SVG from E1's recorded results (STAGE_8_PLAN 15.6, 15.12).

    python tools/ml_figures.py          writes docs/ml/figures/*.svg
    python tools/ml_figures.py --check  fails if a figure differs from what the recorded results give

Every figure comes from a CSV the CI backtest reproduces exactly (db/evaluation/E1/results), never from typed-in numbers:
- learning-curve.svg       HyperparameterSearch/curve.csv: validation RMSSE against the number of trees (trial 21);
- forecast-actual.svg      FullBacktest/weekly-totals.csv: summed forecast and actual demand per week, origins 5 and 6;
- residuals.svg            FullBacktest/residuals.csv: forecast minus actual per series and week, origins 5 and 6;
- occurrence.svg           FullBacktest/occurrence.csv: the confusion matrix of demand occurrence, origins 5 and 6;
- importance.svg           FullBacktest/importance.csv: permutation importance of the most important features, per class;
- importance-groups.svg    FullBacktest/importance-groups.csv: permutation importance of the feature groups, per class;
- contributions.svg        FullBacktest/contributions.csv: the local explanation of one forecast (ML.NET's feature
                           contributions), the busiest intermittent series one week after the window.
Origins 5 and 6 are the last validation origins; the test origins were opened once, for the final test.
Plain SVG, no plotting library: the same inputs always give the same bytes.
"""
import csv
import gzip
import math
import pathlib
import sys
from html import escape

ROOT = pathlib.Path(__file__).resolve().parent.parent
RESULTS = ROOT / "db" / "evaluation" / "E1" / "results"
FIGURES = ROOT / "docs" / "ml" / "figures"
WIDTH, HEIGHT = 720, 400
LEFT, RIGHT, TOP, BOTTOM = 80, 20, 50, 70
INK, GRID, BLUE, ORANGE = "#1f2937", "#d1d5db", "#2563eb", "#ea580c"


def rows(path: pathlib.Path) -> list[dict[str, str]]:
    with path.open(encoding="utf-8", newline="") as handle:
        return list(csv.DictReader(handle))


def number(value: float) -> str:
    text = f"{value:.1f}"
    return text[:-2] if text.endswith(".0") else text


def svg(title: str, body: list[str], subtitle: str, height: int = HEIGHT) -> str:
    head = (f'<svg xmlns="http://www.w3.org/2000/svg" width="{WIDTH}" height="{height}" viewBox="0 0 {WIDTH} {height}" '
            f'role="img" aria-label="{escape(title)}" font-family="sans-serif" font-size="12" fill="{INK}">')
    parts = [head, f"<title>{escape(title)}</title>", f'<rect width="{WIDTH}" height="{height}" fill="#ffffff"/>',
             f'<text x="{LEFT}" y="22" font-size="15" font-weight="bold">{escape(title)}</text>',
             f'<text x="{LEFT}" y="40" font-size="11">{escape(subtitle)}</text>']
    return "\n".join(parts + body + ["</svg>", ""])


def nice_step(span: float, ticks: int = 5) -> float:
    """A round tick step (1, 2, 2.5 or 5 times a power of ten) giving about <ticks> intervals over <span>."""
    raw = span / ticks
    power = 10 ** math.floor(math.log10(raw))
    return next(m * power for m in (1, 2, 2.5, 5, 10) if m * power >= raw)


def nice_range(low: float, high: float, ticks: int = 5) -> tuple[float, float, int]:
    step = nice_step(high - low, ticks)
    start, end = math.floor(low / step) * step, math.ceil(high / step) * step
    return start, end, round((end - start) / step)


def label(v: float) -> str:
    if abs(v) >= 1000:
        return f"{v:,.0f}"
    if abs(v) >= 1 or v == 0:
        return number(v)
    return f"{v:.3f}".rstrip("0")


def axes(x_label: str, y_label: str, y_min: float, y_max: float, ticks: int = 5) -> tuple[list[str], callable]:
    y_min, y_max, ticks = nice_range(y_min, y_max, ticks)
    plot_h = HEIGHT - TOP - BOTTOM

    def y_of(v: float) -> float:
        return TOP + plot_h * (1 - (v - y_min) / (y_max - y_min))

    body = []
    for k in range(ticks + 1):
        v = y_min + (y_max - y_min) * k / ticks
        y = y_of(v)
        body.append(f'<line x1="{LEFT}" y1="{y:.1f}" x2="{WIDTH - RIGHT}" y2="{y:.1f}" stroke="{GRID}"/>')
        body.append(f'<text x="{LEFT - 6}" y="{y + 4:.1f}" text-anchor="end">{label(v)}</text>')
    body.append(f'<text x="{(LEFT + WIDTH - RIGHT) / 2:.0f}" y="{HEIGHT - BOTTOM + 34}" text-anchor="middle">{escape(x_label)}</text>')
    body.append(f'<text transform="translate(16 {(TOP + HEIGHT - BOTTOM) / 2:.0f}) rotate(-90)" text-anchor="middle">{escape(y_label)}</text>')
    return body, y_of


def line(points: list[tuple[float, float]], colour: str) -> list[str]:
    path = " ".join(f"{'M' if i == 0 else 'L'}{x:.1f},{y:.1f}" for i, (x, y) in enumerate(points))
    return [f'<path d="{path}" fill="none" stroke="{colour}" stroke-width="2"/>'] + \
        [f'<circle cx="{x:.1f}" cy="{y:.1f}" r="3" fill="{colour}"/>' for x, y in points]


def learning_curve() -> str:
    data = rows(RESULTS / "HyperparameterSearch" / "curve.csv")
    trees = [int(r["trees"]) for r in data]
    rmsse = [float(r["validation_rmsse"]) for r in data]
    low, high = min(rmsse), max(rmsse)
    body, y_of = axes("Trees in the ensemble", "Validation RMSSE", low, high)
    plot_w = WIDTH - LEFT - RIGHT

    def x_of(t: int) -> float:
        return LEFT + plot_w * (t - trees[0]) / (trees[-1] - trees[0])

    for t in trees:
        body.append(f'<text x="{x_of(t):.1f}" y="{HEIGHT - BOTTOM + 18}" text-anchor="middle">{t}</text>')
    body += line([(x_of(t), y_of(v)) for t, v in zip(trees, rmsse)], BLUE)
    return svg("Learning curve of the FastTree model (E1, trial 21)", body,
               "Validation RMSSE (origins 1-6) of the first k trees of the trained ensemble; HyperparameterSearch/curve.csv")


def forecast_actual() -> str:
    data = rows(RESULTS / "FullBacktest" / "weekly-totals.csv")
    origins = sorted({int(r["origin"]) for r in data})
    values = [float(r[c]) for r in data for c in ("forecast", "actual")]
    body, y_of = axes("Target week (index in the 104-week window)", "Demand, summed over every series (units)", 0, max(values))
    periods = sorted({int(r["period"]) for r in data})
    plot_w = WIDTH - LEFT - RIGHT

    def x_of(p: int) -> float:
        return LEFT + plot_w * (p - periods[0]) / (periods[-1] - periods[0])

    for p in periods[::2]:
        body.append(f'<text x="{x_of(p):.1f}" y="{HEIGHT - BOTTOM + 18}" text-anchor="middle">{p}</text>')
    dash = {origins[0]: "", origins[-1]: ' stroke-dasharray="6 4"'}
    for origin in origins:
        part = [r for r in data if int(r["origin"]) == origin]
        for column, colour in (("actual", INK), ("forecast", BLUE)):
            points = [(x_of(int(r["period"])), y_of(float(r[column]))) for r in part]
            path = " ".join(f"{'M' if i == 0 else 'L'}{x:.1f},{y:.1f}" for i, (x, y) in enumerate(points))
            body.append(f'<path d="{path}" fill="none" stroke="{colour}" stroke-width="2"{dash[origin]}/>')
    legend_y = HEIGHT - 12
    for k, (name, colour) in enumerate((("actual", INK), ("forecast of the chosen methods", BLUE))):
        x = LEFT + 230 * k
        body.append(f'<line x1="{x}" y1="{legend_y}" x2="{x + 25}" y2="{legend_y}" stroke="{colour}" stroke-width="2"/>')
        body.append(f'<text x="{x + 30}" y="{legend_y + 4}" font-size="11">{escape(name)}</text>')
    body.append(f'<text x="{WIDTH - RIGHT}" y="{legend_y + 4}" text-anchor="end" font-size="11">solid: origin {origins[0]}, dashed: origin {origins[-1]}</text>')
    return svg("Forecast against actual demand (E1, validation origins 5-6)", body,
               "Each series' method chosen on validation, summed per target week; scored weeks only; FullBacktest/weekly-totals.csv")


def residuals() -> str:
    data = rows(RESULTS / "FullBacktest" / "residuals.csv")
    counts = [int(r["weeks"]) for r in data]
    labels = [("< " + r["to"]) if r["from"] == "-inf" else ("≥ " + r["from"]) if r["to"] == "inf" else r["from"] for r in data]
    body, y_of = axes("Forecast minus actual, units (bin starts at the label)", "Series-weeks", 0, max(counts))
    plot_w = WIDTH - LEFT - RIGHT
    width = plot_w / len(counts)
    for k, (count, label) in enumerate(zip(counts, labels)):
        x = LEFT + k * width
        y = y_of(count)
        body.append(f'<rect x="{x + 1:.1f}" y="{y:.1f}" width="{width - 2:.1f}" height="{HEIGHT - BOTTOM - y:.1f}" fill="{BLUE}"><title>{escape(label)}: {count}</title></rect>')
        if k % 2 == 0 or k == len(counts) - 1:
            body.append(f'<text x="{x + width / 2:.1f}" y="{HEIGHT - BOTTOM + 18}" text-anchor="middle" font-size="10">{escape(label)}</text>')
    return svg("Residuals of the chosen methods (E1, validation origins 5-6)", body,
               "Forecast minus actual per series and week, in one-unit bins; scored weeks only; FullBacktest/residuals.csv")


def occurrence() -> str:
    data = {r["group"]: r for r in rows(RESULTS / "FullBacktest" / "occurrence.csv")}
    groups = [g for g in ("INTERMITTENT", "LUMPY", "All classes") if g in data]
    body = []
    cell, gap = 70, 70
    for k, group in enumerate(groups):
        r = data[group]
        x0, y0 = LEFT + k * (2 * cell + gap), TOP + 50
        body.append(f'<text x="{x0 + cell}" y="{y0 - 24}" text-anchor="middle" font-weight="bold">{escape(group.title() if group.isupper() else group)}</text>')
        body.append(f'<text x="{x0 + cell / 2}" y="{y0 - 8}" text-anchor="middle" font-size="9">forecast demand</text>')
        body.append(f'<text x="{x0 + 1.5 * cell}" y="{y0 - 8}" text-anchor="middle" font-size="9">forecast none</text>')
        total = int(r["weeks"])
        cells = [("true_positive", 0, 0, "hit"), ("false_negative", 1, 0, "missed"), ("false_positive", 0, 1, "false alarm"), ("true_negative", 1, 1, "correct zero")]
        for column, cx, cy, label in cells:
            count = int(r[column])
            shade = int(235 - 175 * count / total) if total else 235
            colour = f"#{shade:02x}{shade:02x}ff"
            x, y = x0 + cx * cell, y0 + cy * cell
            body.append(f'<rect x="{x}" y="{y}" width="{cell}" height="{cell}" fill="{colour}" stroke="{INK}"/>')
            body.append(f'<text x="{x + cell / 2}" y="{y + cell / 2 - 4}" text-anchor="middle" font-weight="bold">{count:,}</text>')
            body.append(f'<text x="{x + cell / 2}" y="{y + cell / 2 + 12}" text-anchor="middle" font-size="10">{label}</text>')
        body.append(f'<text x="{x0 - 6}" y="{y0 + cell / 2}" text-anchor="end" font-size="10">demand</text>')
        body.append(f'<text x="{x0 - 6}" y="{y0 + 1.5 * cell}" text-anchor="end" font-size="10">none</text>')
        stats = f"precision {float(r['precision']):.2f}, recall {float(r['recall']):.2f}, accuracy {float(r['accuracy']):.2f}"
        body.append(f'<text x="{x0 + cell}" y="{y0 + 2 * cell + 20}" text-anchor="middle" font-size="10">{escape(stats)}</text>')
    return svg("Demand occurrence: forecast against actual (E1, validation origins 5-6)", body,
               "Demand forecast when the chosen method gives at least 0.5; rows: actual, columns: forecast; FullBacktest/occurrence.csv")


# The features as a reader knows them; the code names stay in brackets so the tables and the CSVs can be found.
FEATURE_NAMES = {
    "Lag1": "demand 1 week before", "Lag2": "demand 2 weeks before", "Lag4": "demand 4 weeks before",
    "Lag13": "demand 13 weeks before", "LagSeason": "demand a year before", "Mean4": "mean of 4 weeks",
    "Mean13": "mean of 13 weeks", "MeanSeason": "mean of 52 weeks", "NonZeroRate13": "weeks with demand, 13",
    "NonZeroRateSeason": "weeks with demand, 52", "PeriodsSinceDemand": "weeks since demand", "MeanDemandSize": "mean order size",
    "SeasonPosition": "season position", "SeasonWeight": "seasonal weight", "WeeksToHarvest": "weeks to harvest",
    "SeasonPhase": "season phase", "PeerMean13": "peer demand, 13 weeks", "Horizon": "horizon", "Hub": "hub",
    "Category": "category", "Brand": "brand", "DemandClass": "demand class",
    "SeasonalHistory": "seasonal history", "RecentHistory": "recent history", "PeerDemand": "peer demand", "Calendar": "calendar",
}
CLASSES = [("INTERMITTENT", "Intermittent"), ("LUMPY", "Lumpy"), ("SMOOTH", "Smooth"), ("ERRATIC", "Erratic (fewer than 30 series)")]


def bar_panels(panels: list[tuple[str, list[tuple[str, float]]]], top: int, panel_h: int, colour: str) -> list[str]:
    """Horizontal bars in a 2 x 2 grid, one panel per class, each with its own scale and its values written at the bars."""
    body = []
    panel_w = (WIDTH - 40) / 2
    for k, (name, items) in enumerate(panels):
        x0, y0 = 20 + (k % 2) * panel_w, top + (k // 2) * panel_h
        body.append(f'<text x="{x0:.0f}" y="{y0:.0f}" font-weight="bold">{escape(name)}</text>')
        label_w, bar_w = 165, panel_w - 165 - 60
        largest = max((v for _, v in items), default=1) or 1
        row_h = (panel_h - 40) / max(len(items), 1)
        for j, (feature, value) in enumerate(items):
            y = y0 + 12 + j * row_h
            width = max(bar_w * max(value, 0) / largest, 1)
            body.append(f'<text x="{x0 + label_w - 6:.1f}" y="{y + row_h / 2 + 4:.1f}" text-anchor="end" font-size="11">'
                        f'{escape(FEATURE_NAMES.get(feature, feature))}</text>')
            body.append(f'<rect x="{x0 + label_w:.1f}" y="{y + 2:.1f}" width="{width:.1f}" height="{row_h - 4:.1f}" rx="2" fill="{colour}">'
                        f'<title>{escape(feature)}: {value:.4f}</title></rect>')
            body.append(f'<text x="{x0 + label_w + width + 4:.1f}" y="{y + row_h / 2 + 4:.1f}" font-size="10">{value:.3f}</text>')
    return body


def importance() -> str:
    data = rows(RESULTS / "FullBacktest" / "importance.csv")
    panels = [(label, [(r["feature"], float(r["rmse_increase"])) for r in data if r["demand_class"] == code][:8]) for code, label in CLASSES]
    body = bar_panels(panels, 70, 210, BLUE)
    return svg("Permutation feature importance per class (E1, validation origin 6)", body,
               "RMSE rise in units when a feature is shuffled; 8 largest per class, own scale per panel; FullBacktest/importance.csv",
               height=500)


def importance_groups() -> str:
    data = rows(RESULTS / "FullBacktest" / "importance-groups.csv")
    panels = [(label, [(r["feature_group"], float(r["rmse_increase"])) for r in data if r["demand_class"] == code]) for code, label in CLASSES]
    body = bar_panels(panels, 70, 160, BLUE)
    return svg("Permutation importance of the feature groups (E1, validation origin 6)", body,
               "RMSE rise in units when a whole group is shuffled; own scale per panel; FullBacktest/importance-groups.csv",
               height=400)


def contributions() -> str:
    """The final model's forecast for the intermittent showcase series, one week ahead, and its ten largest contributions."""
    data = [r for r in rows(RESULTS / "FullBacktest" / "contributions.csv") if r["demand_class"] == "INTERMITTENT" and r["horizon"] == "1"]
    items = [(r["feature"], float(r["contribution"])) for r in data][:10]
    first = data[0]
    largest = max(abs(v) for _, v in items) or 1
    label_w, top, row_h = 200, 80, 26
    zero = LEFT + label_w + (WIDTH - LEFT - label_w - RIGHT - 60) / 2
    half = (WIDTH - LEFT - label_w - RIGHT - 60) / 2
    body = [f'<line x1="{zero:.1f}" y1="{top - 6}" x2="{zero:.1f}" y2="{top + row_h * len(items) + 2}" stroke="{INK}"/>']
    for j, (feature, value) in enumerate(items):
        y = top + j * row_h
        width = max(half * abs(value) / largest, 1)
        x = zero if value >= 0 else zero - width
        colour = ORANGE if value >= 0 else BLUE
        body.append(f'<text x="{LEFT + label_w - 8}" y="{y + row_h / 2 + 4:.1f}" text-anchor="end" font-size="11">'
                    f'{escape(FEATURE_NAMES.get(feature, feature))}</text>')
        body.append(f'<rect x="{x:.1f}" y="{y + 3:.1f}" width="{width:.1f}" height="{row_h - 6}" rx="2" fill="{colour}">'
                    f'<title>{escape(feature)}: {value:+.4f}</title></rect>')
        text_x, anchor = (x + width + 4, "start") if value >= 0 else (x - 4, "end")
        body.append(f'<text x="{text_x:.1f}" y="{y + row_h / 2 + 4:.1f}" text-anchor="{anchor}" font-size="10">{value:+.3f}</text>')
    legend_y = top + row_h * len(items) + 28
    for k, (name, colour) in enumerate((("raises the forecast", ORANGE), ("lowers the forecast", BLUE))):
        x = LEFT + label_w + 180 * k
        body.append(f'<rect x="{x}" y="{legend_y - 9}" width="12" height="12" rx="2" fill="{colour}"/>')
        body.append(f'<text x="{x + 18}" y="{legend_y + 1}" font-size="11">{escape(name)}</text>')
    body.append(f'<text x="{LEFT}" y="{legend_y + 24}" font-size="11">Forecast {float(first["forecast"]):.3f} units a week; '
                f'contributions in the log of the forecast (Tweedie link), not additive: ML.NET tree-path attribution.</text>')
    with gzip.open(RESULTS.parent / "warehouse_copy.csv.gz", "rt", encoding="utf-8", newline="") as handle:
        hub = next(r for r in csv.DictReader(handle) if r["warehouse_id"] == first["warehouse_id"])
    with gzip.open(RESULTS.parent / "part_snapshot.csv.gz", "rt", encoding="utf-8", newline="") as handle:
        part = next(r for r in csv.DictReader(handle) if r["part_id"] == first["group_id"])
    return svg(f"Why the model forecasts this: {part['description']} {part['oem_part_number']}, {hub['code']} (E1)", body,
               "The final model's forecast one week after the window for the busiest intermittent series; FullBacktest/contributions.csv",
               height=legend_y + 44)


FIGURES_BY_NAME = {"learning-curve.svg": learning_curve, "forecast-actual.svg": forecast_actual, "residuals.svg": residuals,
                   "occurrence.svg": occurrence, "importance.svg": importance, "importance-groups.svg": importance_groups,
                   "contributions.svg": contributions}


def main() -> int:
    check = "--check" in sys.argv
    FIGURES.mkdir(parents=True, exist_ok=True)
    stale = []
    for name, draw in FIGURES_BY_NAME.items():
        content = draw().encode("utf-8")
        target = FIGURES / name
        if check:
            if not target.exists() or target.read_bytes().replace(b"\r\n", b"\n") != content:
                stale.append(name)
        else:
            target.write_bytes(content)
    if stale:
        print("Out of date with the recorded results (run python tools/ml_figures.py): " + ", ".join(stale))
        return 1
    print("wrote " + ", ".join(FIGURES_BY_NAME) if not check else "ML figures match the recorded results.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
