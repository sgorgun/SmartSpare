"""The docs job's checks (CI "Docs and repository checks"; tools/check.sh docs): fast, without a build.

- Every relative link in a tracked Markdown file points to a file or folder that exists (anchors are not checked).
- Every workflow, the Dependabot file and docker-compose.yml parse as YAML (when PyYAML is installed; CI installs it).
- infra/always-on-windows.txt parses (tools/always-on.sh refuses a malformed window).
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LINK = re.compile(r"\[[^\]]*\]\(([^)\s]+)(?:\s+\"[^\"]*\")?\)")


def tracked(suffix: str) -> list[str]:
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


def main() -> int:
    links = broken_links()
    yamls = bad_yaml()
    windows = subprocess.run(["bash", "tools/always-on.sh", "2026-12-01"], cwd=ROOT, capture_output=True, text=True)
    for problem in links:
        print("broken link: " + problem)
    for problem in yamls:
        print("invalid YAML: " + problem)
    if windows.returncode != 0:
        print("infra/always-on-windows.txt: " + windows.stderr.strip())
    if links or yamls or windows.returncode != 0:
        return 1
    print(f"Links of {len(tracked('.md'))} Markdown files, the YAML files and the always-on windows are valid.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
