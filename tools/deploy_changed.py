#!/usr/bin/env python3
"""Deploys every service changed since its last deployment: the daily batched deploy (STAGE_9_PLAN 7.2, ADR 0009 amendment 6).

For each generated deploy workflow (.github/workflows/deploy-<name>.yml) it finds the newest run on main whose deploy job
actually ran and succeeded (a push run whose job was skipped because DEPLOY_ON_PUSH is not 'true' does not count), diffs
that commit with HEAD against the workflow's own push path filter, and dispatches the workflow on main for each service
with a change. Each dispatched run waits for main's green CI on its commit, migrates, deploys and smoke-tests as on a push.

Usage (GH_TOKEN with actions:write; run by .github/workflows/daily-deploy.yml):
  python tools/deploy_changed.py [--dry-run] [--all]
"""
import json
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
WORKFLOWS = ROOT / ".github" / "workflows"


def gh(*args: str) -> str:
    return subprocess.run(["gh", *args], cwd=ROOT, check=True, capture_output=True, text=True).stdout


def git(*args: str) -> subprocess.CompletedProcess[str]:
    return subprocess.run(["git", *args], cwd=ROOT, capture_output=True, text=True)


def push_paths(workflow: pathlib.Path) -> list[str]:
    """The workflow's `on.push.paths` list, read from the generated file (exact, as the generator wrote it)."""
    paths, inside = [], False
    for line in workflow.read_text(encoding="utf-8").splitlines():
        if line.strip() == "paths:":
            inside = True
            continue
        if inside:
            m = re.match(r"^\s+- '(.+)'$", line)
            if not m:
                break
            paths.append(m.group(1))
    return paths


def glob_regex(glob: str) -> re.Pattern[str]:
    out, i = "", 0
    while i < len(glob):
        if glob.startswith("**", i):
            out, i = out + ".*", i + 2
        elif glob[i] == "*":
            out, i = out + "[^/]*", i + 1
        else:
            out, i = out + re.escape(glob[i]), i + 1
    return re.compile("^" + out + "$")


def last_deployed(workflow: str) -> str | None:
    """The commit of the newest run on main whose deploy job ran and succeeded."""
    runs = json.loads(gh("run", "list", "--workflow", workflow, "--branch", "main", "--status", "success",
                         "--limit", "30", "--json", "databaseId,headSha"))
    for run in runs:
        jobs = json.loads(gh("run", "view", str(run["databaseId"]), "--json", "jobs"))["jobs"]
        if any(j["conclusion"] == "success" for j in jobs):
            return run["headSha"]
    return None


def main() -> int:
    dry_run, everything = "--dry-run" in sys.argv, "--all" in sys.argv
    head = git("rev-parse", "HEAD").stdout.strip()
    plan = []
    for workflow in sorted(WORKFLOWS.glob("deploy-*.yml")):
        since = None if everything else last_deployed(workflow.name)
        if since is None:
            plan.append((workflow.name, "deploy (no earlier deployment found)" if not everything else "deploy (--all)"))
            continue
        if since == head:
            plan.append((workflow.name, f"up to date ({head[:7]})"))
            continue
        diff = git("diff", "--name-only", since, head)
        if diff.returncode != 0:
            plan.append((workflow.name, f"deploy ({since[:7]} is not in this history)"))
            continue
        filters = [glob_regex(p) for p in push_paths(workflow)]
        hits = [p for p in diff.stdout.split() if any(f.match(p) for f in filters)]
        plan.append((workflow.name, f"deploy ({len(hits)} changed paths since {since[:7]})" if hits else f"unchanged since {since[:7]}"))

    for name, what in plan:
        print(f"{name:32} {what}")
    to_deploy = [name for name, what in plan if what.startswith("deploy")]
    print(f"== {len(to_deploy)} of {len(plan)} to deploy at {head[:7]}" + (" (dry run, nothing dispatched)" if dry_run else ""))
    if not dry_run:
        for name in to_deploy:
            gh("workflow", "run", name, "--ref", "main")
            print(f"dispatched {name}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
