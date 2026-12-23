"""The docs job's checks (CI "Docs and repository checks"; tools/check.sh docs): fast, without a build.

- Every relative link in a tracked Markdown file points to a file or folder that exists (anchors are not checked).
- Every workflow, the Dependabot file and docker-compose.yml parse as YAML (when PyYAML is installed; CI installs it).
- infra/always-on-windows.txt parses (tools/always-on.sh refuses a malformed window).
- The ML documents (docs/ml) agree with the code and the recorded results (`ml_drift`): no marker of work that is done
  ("follows in 8...", "by 11 Dec", "if it costs little"); the coverage gate they quote equals tools/check.sh; E1's demand rows
  and hub x part pairs equal its dataset card, the series the training reads and the gate scores equal the recorded results;
  every hyperparameter set they quote is `FastTreeSettings.Chosen` or `.Default`; every SHA-256 they quote is E1's data or
  model hash; every link into docs/ml with an anchor names a heading that exists.
- Every workflow with a job in the `production` environment (the Azure OIDC login and the production secrets) queues its
  runs (`cancel-in-progress: false`, so a deploy is never cancelled mid-migration), and no such job runs for a pull request
  (the environment accepts only `main`, STAGE_8_PLAN 15.36).
- The system is described as what it is, a gateway and six services (ADR 0015, #641): the word "monolith" appears only in
  the decision history (ADR 0002, 0011, 0015 and the ADR index), in the quoted BA text of REQUIREMENTS.md and in the dated
  stage plans. The file name of ADR 0002 in a link does not count.
- The database figures the current documents quote are those of the reference DDL (tools/database_statistics.py).
"""
import pathlib
import re
import subprocess
import sys

import database_statistics

ROOT = pathlib.Path(__file__).resolve().parent.parent
LINK = re.compile(r"\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")


def tracked(suffix: str | tuple[str, ...]) -> list[str]:
    files = subprocess.run(["git", "ls-files"], cwd=ROOT, check=True, capture_output=True, text=True).stdout.split()
    return [f for f in files if f.endswith(suffix)]


def broken_links() -> list[str]:
    problems = []
    for name in tracked(".md"):
        path = ROOT / name
        in_code = False
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            if line.lstrip().startswith("```"):
                in_code = not in_code
                continue
            if in_code:
                continue
            for target in LINK.findall(line):
                if re.match(r"^[a-z][a-z0-9+.-]*:", target) or target.startswith("#") or target.startswith("<"):
                    continue   # absolute URL, mailto, same-page anchor
                file_part = target.split("#", 1)[0].split("?", 1)[0]
                if not file_part:
                    continue
                resolved = (ROOT / file_part.lstrip("/")) if file_part.startswith("/") else (path.parent / file_part)
                if not resolved.exists():
                    problems.append(f"{name}:{number}: {target}")
    return problems


def bad_yaml() -> list[str]:
    try:
        import yaml  # noqa: PLC0415 (optional locally)
    except ImportError:
        print("PyYAML not installed: YAML files not parsed (CI installs it)")
        return []
    problems = []
    for name in [f for f in tracked(".yml") if f.startswith(".github/") or f == "docker-compose.yml"]:
        try:
            yaml.safe_load((ROOT / name).read_text(encoding="utf-8"))
        except yaml.YAMLError as error:
            problems.append(f"{name}: {error}")
    return problems


ML_DOCS = "docs/ml/"
STALE_MARKERS = re.compile(r"follows in 8|\bby \d{1,2} Dec\b|if it costs little|\*planned\*|\bnot built yet\b", re.IGNORECASE)
GATE = re.compile(r"gate[^|]{0,60}?\*{0,2}(\d{2}) %")
SETTINGS = re.compile(r"(\d+) trees, (\d+) leaves, (?:at least )?(\d+) (?:examples )?per leaf, learning rate ([\d.]*\d),"
                      r" Tweedie power ([\d.]*\d)")
HASH = re.compile(r"\b[0-9a-f]{64}\b")
E1 = ROOT / "db" / "evaluation" / "E1"


def slug(heading: str) -> str:
    """GitHub's anchor of a Markdown heading: lower case, punctuation but hyphens dropped, spaces to hyphens."""
    return re.sub(r"[^\w\- ]", "", heading.strip().lower()).replace(" ", "-")


def anchors(path: pathlib.Path) -> set[str]:
    found: dict[str, int] = {}
    result = set()
    in_code = False
    for line in path.read_text(encoding="utf-8").splitlines():
        if line.lstrip().startswith("```"):
            in_code = not in_code
        if in_code or not line.startswith("#"):
            continue
        base = slug(line.lstrip("#"))
        count = found.get(base, 0)
        found[base] = count + 1
        result.add(base if count == 0 else f"{base}-{count}")
    return result


def settings(name: str) -> tuple[str, ...]:
    """A FastTreeSettings preset as the docs write it: trees, leaves, per leaf, learning rate, Tweedie power."""
    source = (ROOT / "src/Modules/Forecasting/SmartSpare.Modules.Forecasting/Infrastructure/Ml/FastTreeModel.cs").read_text(encoding="utf-8")
    match = re.search(rf"FastTreeSettings {name} {{ get; }} = new\(([^)]*)\)", source)
    values = [v.strip() for v in match.group(1).split(",")] if match else []
    return tuple(values[:5])


def ml_drift() -> list[str]:
    problems = []
    docs = [name for name in tracked(".md") if name.startswith(ML_DOCS)]
    texts = {name: (ROOT / name).read_text(encoding="utf-8") for name in docs}

    for name, text in texts.items():
        for number, line in enumerate(text.splitlines(), 1):
            if marker := STALE_MARKERS.search(line):
                problems.append(f"{name}:{number}: a marker of work that is done or planned: '{marker.group(0)}'")

    check = (ROOT / "tools" / "check.sh").read_text(encoding="utf-8")
    gate = re.search(r"COVERAGE_THRESHOLD:-(\d+)", check)
    criteria = texts.get(ML_DOCS + "ML_CRITERIA.md", "")
    quoted = {m.group(1) for line in criteria.splitlines() if "coverage" in line.lower() for m in GATE.finditer(line)}
    if not gate or not quoted:
        problems.append("ML_CRITERIA.md: no coverage gate found to compare with tools/check.sh")
    elif quoted != {gate.group(1)}:
        problems.append(f"ML_CRITERIA.md quotes the coverage gate as {sorted(quoted)} %, tools/check.sh has {gate.group(1)} %")

    card = (E1 / "README.md").read_text(encoding="utf-8")
    rows = re.search(r"\| Demand rows \| (\d+) .*?, (\d+) hub x part series", card)
    choices = (E1 / "results/FullBacktest/choices.csv").read_text(encoding="utf-8").splitlines()
    training = sum(int(line.split(",")[2]) for line in choices if line.startswith("ALL,"))
    policy = (E1 / "results/FullBacktest/policy.csv").read_text(encoding="utf-8").splitlines()[1:]
    gated = sum(int(line.split(",")[1]) for line in policy if line)
    expected = {"demand rows": f"{int(rows.group(1)):,}" if rows else "?", "hub × part pairs": f"{int(rows.group(2)):,}" if rows else "?"}
    for name, text in texts.items():
        for number, line in enumerate(text.splitlines(), 1):
            for value in re.findall(r"(?<![\d,])(\d{2,3},\d{3}) (?:weekly )?demand rows", line):
                if value != expected["demand rows"]:
                    problems.append(f"{name}:{number}: {value} demand rows, E1's card has {expected['demand rows']}")
            for value in re.findall(r"(?<![\d,])(\d,\d{3}) hub [x×] part (?:pairs|series)", line):
                if value != expected["hub × part pairs"]:
                    problems.append(f"{name}:{number}: {value} hub x part pairs, E1's card has {expected['hub × part pairs']}")
    report = texts.get(ML_DOCS + "ML_REPORT.md", "")
    for count, label in ((training, "the series the training reads"), (gated, "the series the gate scores")):
        if f"| **{count:,}** |" not in report:
            problems.append(f"ML_REPORT.md: the series counts table has no row for {label} ({count:,}, from the recorded results)")

    chosen, default = settings("Chosen"), settings("Default")
    if not chosen or not default:
        problems.append("FastTreeModel.cs: FastTreeSettings.Chosen or .Default not found")
    for name, text in texts.items():
        for match in SETTINGS.finditer(text.replace("\n", " ")):
            if match.groups() not in (chosen, default):
                problems.append(f"{name}: hyperparameters '{match.group(0)}' are neither FastTreeSettings.Chosen {chosen} nor .Default")
    if not any(chosen == m.groups() for m in SETTINGS.finditer(report.replace("\n", " "))):
        problems.append(f"ML_REPORT.md never states FastTreeSettings.Chosen {chosen}")

    hashes = {(E1 / f"results/FullBacktest/{f}").read_text(encoding="utf-8").strip() for f in ("data.sha256", "model.sha256")}
    for name, text in texts.items():
        for value in set(HASH.findall(text)) - hashes:
            problems.append(f"{name}: SHA-256 {value[:12]}... is neither E1's data hash nor its model hash")

    targets = {name: anchors(ROOT / name) for name in docs}
    for name in tracked(".md"):
        path = ROOT / name
        for number, line in enumerate(path.read_text(encoding="utf-8").splitlines(), 1):
            for target in LINK.findall(line):
                if "#" not in target or re.match(r"^[a-z][a-z0-9+.-]*:", target):
                    continue
                file_part, anchor = target.split("#", 1)
                resolved = (path.parent / file_part).resolve() if file_part else path.resolve()
                try:
                    relative = resolved.relative_to(ROOT).as_posix()
                except ValueError:
                    continue
                if relative in targets and anchor not in targets[relative]:
                    problems.append(f"{name}:{number}: no heading #{anchor} in {relative}")
    return problems


def production_rules() -> list[str]:
    try:
        import yaml  # noqa: PLC0415 (optional locally)
    except ImportError:
        return []
    problems = []
    for name in [f for f in tracked(".yml") if f.startswith(".github/workflows/")]:
        try:
            workflow = yaml.safe_load((ROOT / name).read_text(encoding="utf-8")) or {}
        except yaml.YAMLError:
            continue   # reported by bad_yaml
        jobs = {key: job for key, job in (workflow.get("jobs") or {}).items()
                if isinstance(job, dict) and job.get("environment") == "production"}
        if not jobs:
            continue
        concurrency = workflow.get("concurrency")
        if not isinstance(concurrency, dict) or concurrency.get("cancel-in-progress") is not False:
            problems.append(f"{name}: a workflow that uses the production environment needs a concurrency group with "
                            "cancel-in-progress: false")
        triggers = workflow.get("on", workflow.get(True)) or {}   # PyYAML reads the key `on` as True
        triggers = [triggers] if isinstance(triggers, str) else list(triggers)
        if any(t in ("pull_request", "pull_request_target") for t in triggers):
            for key, job in jobs.items():
                condition = str(job.get("if", ""))
                if condition.replace('"', "'").strip() != "github.event_name == 'workflow_dispatch'":
                    problems.append(f"{name}: job '{key}' uses the production environment in a workflow that runs for "
                                    "pull requests; give it `if: github.event_name == 'workflow_dispatch'`")
    return problems


STYLE_WORD = re.compile(r"monolith", re.IGNORECASE)
STYLE_ADR_FILE = "0002-modular-monolith.md"
STYLE_HISTORY = re.compile(r"^docs/adr/(README|0002-[^/]*|0011-[^/]*|0015-[^/]*)\.md$|^docs/stage-\d+/[^/]*PLAN[^/]*\.md$|^tools/check_docs\.py$")
STYLE_QUOTED = "docs/requirements/REQUIREMENTS.md"
STYLE_SUFFIXES = (".md", ".py", ".sh", ".yml", ".cs", ".razor", ".bicep", ".sql", ".dot", ".dbml", ".svg", ".drawio", ".json", ".txt", ".html")


def architecture_wording() -> list[str]:
    problems = []
    for name in tracked(STYLE_SUFFIXES):
        if STYLE_HISTORY.match(name):
            continue
        for number, line in enumerate((ROOT / name).read_text(encoding="utf-8", errors="replace").splitlines(), 1):
            line = line.replace(STYLE_ADR_FILE, "")
            if name == STYLE_QUOTED:
                line = re.sub(r'"[^"]*"', "", line)   # the BA's own words
            if STYLE_WORD.search(line):
                problems.append(f"{name}:{number}: the system is a gateway and six services (ADR 0015), not a monolith")
    return problems


def main() -> int:
    links = broken_links()
    wording = architecture_wording()
    yamls = bad_yaml()
    production = production_rules()
    ml = ml_drift()
    figures = database_statistics.drift()
    windows = subprocess.run(["bash", "tools/always-on.sh", "2026-12-01"], cwd=ROOT, capture_output=True, text=True)
    for problem in links:
        print("broken link: " + problem)
    for problem in yamls:
        print("invalid YAML: " + problem)
    for problem in production:
        print("production environment: " + problem)
    for problem in ml:
        print("ML documents: " + problem)
    for problem in wording:
        print("architecture wording: " + problem)
    for problem in figures:
        print("database figures: " + problem)
    if windows.returncode != 0:
        print("infra/always-on-windows.txt: " + windows.stderr.strip())
    if links or yamls or production or ml or wording or figures or windows.returncode != 0:
        return 1
    print(f"Links of {len(tracked('.md'))} Markdown files, the ML documents, the architecture wording, the database figures, the YAML files, the production workflows and the "
          "always-on windows are valid.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
