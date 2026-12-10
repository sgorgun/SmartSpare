#!/usr/bin/env python3
"""Deploys every service changed since its last deployment: the daily batched deploy (STAGE_9_PLAN 7.2, ADR 0009 amendment 6).

For each generated deploy workflow (.github/workflows/deploy-<name>.yml) it finds the newest run on main whose deploy job
actually ran and succeeded (a push run whose job was skipped because DEPLOY_ON_PUSH is not 'true' does not count), diffs
that commit with HEAD against the workflow's own push path filter, and dispatches the workflow on main for each service
with a change. Each dispatched run waits for main's green CI on its commit, migrates, deploys and smoke-tests as on a push.

The gate (owner, 11 December 2026: the daily deploy has its own schedule, 17:43 UTC): before anything is dispatched,
`--gate` decides whether today's deploy may run. It deploys only if main's post-merge CI on the commit to deploy is
green (it waits for a run still in progress, at most GATE_WAIT_MINUTES, default 50) and the schedule watchdog's latest
finished run is green or explained (WATCHDOG_EXPLANATION, given on a manual dispatch). Otherwise it prints why and the
run skips the deploy; a skip is not a failure.

Usage (GH_TOKEN with actions:write; run by .github/workflows/daily-deploy.yml):
  python tools/deploy_changed.py --gate        (prints the verdict; writes deploy=true|false to GITHUB_OUTPUT)
  python tools/deploy_changed.py [--dry-run] [--all]
  python tools/deploy_changed.py --self-test   (the gate's decisions on fixed inputs; tools/check.sh docs)
"""
import os
import time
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


def gate_decision(head: str, ci_runs: list[dict], watchdog_runs: list[dict], explanation: str) -> tuple[str, list[str]]:
    """'deploy', 'wait' or 'skip', with the reasons. ci_runs: main's CI runs (newest first; headSha, event, status,
    conclusion, databaseId); watchdog_runs: the schedule watchdog's runs on main (newest first)."""
    reasons = []
    post_merge = [r for r in ci_runs if r["headSha"] == head and r["event"] != "pull_request"
                  and r.get("conclusion") not in ("cancelled", "skipped")]
    if not post_merge:
        return "wait", [f"main's post-merge CI on {head[:7]} has not started"]
    ci = post_merge[0]
    if ci["status"] != "completed":
        return "wait", [f"main's post-merge CI on {head[:7]} is {ci['status']} (run {ci['databaseId']})"]
    if ci["conclusion"] != "success":
        return "skip", [f"main's post-merge CI on {head[:7]} is {ci['conclusion']} (run {ci['databaseId']}): fix main first"]
    reasons.append(f"main's post-merge CI on {head[:7]} is green (run {ci['databaseId']})")
    finished = [r for r in watchdog_runs if r["status"] == "completed" and r.get("conclusion") not in ("cancelled", "skipped")]
    if not finished:
        return "skip", reasons + ["the schedule watchdog has no finished run on main"]
    watchdog = finished[0]
    if watchdog["conclusion"] == "success":
        return "deploy", reasons + [f"the schedule watchdog is green (run {watchdog['databaseId']})"]
    if explanation.strip():
        return "deploy", reasons + [f"the schedule watchdog is {watchdog['conclusion']} (run {watchdog['databaseId']}), "
                                    f"explained: {explanation.strip()}"]
    return "skip", reasons + [f"the schedule watchdog is {watchdog['conclusion']} (run {watchdog['databaseId']}) and not "
                              "explained: read its log, fix the late run, or dispatch with -f watchdog_explanation=..."]


def gate() -> int:
    head = git("rev-parse", "HEAD").stdout.strip()
    explanation = os.environ.get("WATCHDOG_EXPLANATION", "")
    deadline = time.monotonic() + 60 * int(os.environ.get("GATE_WAIT_MINUTES", "50"))
    while True:
        ci_runs = json.loads(gh("run", "list", "--workflow", "ci.yml", "--branch", "main", "--limit", "30",
                                "--json", "headSha,event,status,conclusion,databaseId"))
        watchdog_runs = json.loads(gh("run", "list", "--workflow", "schedule-watchdog.yml", "--branch", "main",
                                      "--limit", "20", "--json", "status,conclusion,databaseId"))
        verdict, reasons = gate_decision(head, ci_runs, watchdog_runs, explanation)
        if verdict != "wait":
            break
        if time.monotonic() > deadline:
            verdict, reasons = "skip", reasons + ["waited GATE_WAIT_MINUTES without a finished post-merge CI"]
            break
        print(f"waiting: {reasons[-1]}", flush=True)
        time.sleep(60)
    print(f"== gate: {'DEPLOY' if verdict == 'deploy' else 'SKIPPED, nothing is deployed today'} at {head[:7]}")
    for reason in reasons:
        print(f"- {reason}")
    if "GITHUB_OUTPUT" in os.environ:
        with open(os.environ["GITHUB_OUTPUT"], "a", encoding="utf-8") as out:
            out.write(f"deploy={'true' if verdict == 'deploy' else 'false'}\n")
    return 0


def self_test() -> int:
    head = "a" * 40
    def ci(status="completed", conclusion="success", sha=head, event="push"):
        return {"headSha": sha, "event": event, "status": status, "conclusion": conclusion, "databaseId": 1}
    def wd(conclusion="success", status="completed"):
        return {"status": status, "conclusion": conclusion, "databaseId": 2}
    cases = [
        ("green CI, green watchdog", [ci()], [wd()], "", "deploy"),
        ("CI not started (only a pull request's run)", [ci(event="pull_request")], [wd()], "", "wait"),
        ("CI on an older commit only", [ci(sha="b" * 40)], [wd()], "", "wait"),
        ("CI in progress", [ci(status="in_progress", conclusion="")], [wd()], "", "wait"),
        ("CI red", [ci(conclusion="failure")], [wd()], "", "skip"),
        ("cancelled CI is passed over", [ci(conclusion="cancelled"), ci()], [wd()], "", "deploy"),
        ("watchdog red, not explained", [ci()], [wd("failure")], "", "skip"),
        ("watchdog red, explained", [ci()], [wd("failure")], "demo walk late, rerun green", "deploy"),
        ("watchdog running, previous green", [ci()], [wd(status="in_progress", conclusion=""), wd()], "", "deploy"),
        ("no watchdog run", [ci()], [], "", "skip"),
    ]
    failed = 0
    for name, ci_runs, watchdog_runs, explanation, expected in cases:
        verdict, _ = gate_decision(head, ci_runs, watchdog_runs, explanation)
        ok = verdict == expected
        failed += not ok
        print(f"{'ok  ' if ok else 'FAIL'} {name}: {verdict} (expected {expected})")
    return 1 if failed else 0


def main() -> int:
    if "--self-test" in sys.argv:
        return self_test()
    if "--gate" in sys.argv:
        return gate()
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
