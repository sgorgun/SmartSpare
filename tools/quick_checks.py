"""Static checks of tools/check.sh quick that catch the slips which cost the most CI rounds (owner, 6 December 2026).

Against the merge base with origin/main (or the base given):
- every object a new or changed SQL script creates (function, view, table, trigger, type) is named in
  tools/schema_diff.allow, as the schema diff requires (CLAUDE.md, "Any SQL change");
- when the number of assertion calls in db/tests changes, EXPECTED_ASSERTIONS in tools/verify_database.sh changes by the
  same amount, and the pinned figure appears where the docs quote it;
- every script a workflow runs directly (``tools/<name>.sh`` without ``bash``) is committed executable: a script committed
  without its mode stopped every deploy with "Permission denied" (STAGE_8_PLAN 12.1 F34).
No database and no build: a few seconds.
"""
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
ASSERTION = re.compile(r"pg_temp\.(ok|expect_error|expect_error_containing|expect_denied|uses_index)\(")
CREATED = re.compile(
    r"CREATE\s+(?:OR\s+REPLACE\s+)?(?:FUNCTION|VIEW|MATERIALIZED\s+VIEW|TABLE|TRIGGER|TYPE)\s+(?:IF\s+NOT\s+EXISTS\s+)?"
    r"([a-z_][a-z0-9_]*\.[a-z_][a-z0-9_]*|[a-z_][a-z0-9_]*)", re.IGNORECASE)
RUN_DIRECTLY = re.compile(r"(?<!bash )(?<![\w/.-])(tools/[\w.-]+\.sh)")
DOCS_WITH_COUNT = ["README.md", "docs/architecture/ARCHITECTURE_DECISIONS.md", "docs/architecture/BACKEND_REQUIREMENTS.md"]


def git(*args: str) -> str:
    return subprocess.run(["git", *args], cwd=ROOT, check=True, capture_output=True, text=True).stdout


def at(base: str, path: str) -> str:
    result = subprocess.run(["git", "show", f"{base}:{path}"], cwd=ROOT, capture_output=True, text=True)
    return result.stdout if result.returncode == 0 else ""


def assertions(text_of) -> int:
    return sum(len(ASSERTION.findall(text_of(p))) for p in git("ls-files", "db/tests").split() if p.endswith(".sql"))


def expected(text: str) -> int | None:
    match = re.search(r"^EXPECTED_ASSERTIONS=(\d+)", text, re.MULTILINE)
    return int(match.group(1)) if match else None


def main() -> int:
    base = sys.argv[1] if len(sys.argv) > 1 else git("merge-base", "HEAD", "origin/main").strip()
    problems = []

    allow = (ROOT / "tools" / "schema_diff.allow").read_text(encoding="utf-8")
    changed_sql = [p for p in git("diff", "--name-only", "--diff-filter=AM", base).split() if p.startswith("db/sql/") and p.endswith(".sql")]
    for path in changed_sql:
        before = {m.lower() for m in CREATED.findall(at(base, path))}
        for name in {m.lower() for m in CREATED.findall((ROOT / path).read_text(encoding="utf-8"))} - before:
            short = name.split(".")[-1]
            if short not in allow.lower():
                problems.append(f"{path}: creates {name}, which tools/schema_diff.allow does not name")

    new_count = assertions(lambda p: (ROOT / p).read_text(encoding="utf-8"))
    old_count = assertions(lambda p: at(base, p))
    new_expected = expected((ROOT / "tools" / "verify_database.sh").read_text(encoding="utf-8"))
    old_expected = expected(at(base, "tools/verify_database.sh"))
    if new_expected is not None and old_expected is not None and new_count - old_count != new_expected - old_expected:
        problems.append(
            f"db/tests has {new_count - old_count:+d} assertion call(s) against {base[:7]}, but EXPECTED_ASSERTIONS in "
            f"tools/verify_database.sh moved {new_expected - old_expected:+d} ({old_expected} -> {new_expected})")
    if new_expected is not None and new_expected != old_expected:
        for doc in DOCS_WITH_COUNT:
            if str(new_expected) not in (ROOT / doc).read_text(encoding="utf-8"):
                problems.append(f"{doc} does not quote the new assertion count {new_expected}")

    modes = {line.split()[3]: line.split()[0] for line in git("ls-files", "-s", "tools").splitlines()}
    for workflow in sorted((ROOT / ".github").rglob("*.yml")):
        commands = "\n".join(line for line in workflow.read_text(encoding="utf-8").splitlines() if not line.lstrip().startswith("#"))
        for script in sorted(set(RUN_DIRECTLY.findall(commands))):
            if script in modes and modes[script] != "100755":
                problems.append(f"{workflow.relative_to(ROOT).as_posix()} runs {script}, which is not committed executable "
                                f"(git update-index --chmod=+x {script})")

    for problem in problems:
        print(problem)
    if problems:
        return 1
    print(f"SQL: {len(changed_sql)} changed script(s) covered by schema_diff.allow; assertion count consistent ({new_expected}).")
    return 0


if __name__ == "__main__":
    sys.exit(main())
