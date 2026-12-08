#!/usr/bin/env python3
"""Checks the .NET SDK before a locked restore (STAGE_9_PLAN 8, R6), so a mismatch fails with a clear message instead of a
restore error (NU1004) deep in a job.

1. The SDK that global.json pins (rollForward: disable) is installed.
2. The runtime that SDK bundles is the one the lock files were made with: the SDK adds implicit packages of its own runtime
   version (Microsoft.NET.ILLink.Tasks, Microsoft.AspNetCore.App.Internal.Assets), which the lock files record.

Usage: python tools/sdk_check.py   (tools/check.sh runs it at the start of the restore step)
How to move to a new SDK: .github/CONTRIBUTING.md, "Updating the .NET SDK".
"""
import json
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
LOCK = ROOT / "src" / "Web" / "SmartSpare.Web.Client" / "packages.lock.json"
PROJECT = ROOT / "src" / "Web" / "SmartSpare.Web.Client" / "SmartSpare.Web.Client.csproj"
HOWTO = 'follow .github/CONTRIBUTING.md, "Updating the .NET SDK" (bump global.json, refresh the lock files, one PR)'


def run(*args: str) -> str:
    return subprocess.run(args, cwd=ROOT, check=True, capture_output=True, text=True).stdout


def main() -> int:
    pinned = json.loads((ROOT / "global.json").read_text(encoding="utf-8"))["sdk"]["version"]
    installed = [line.split()[0] for line in run("dotnet", "--list-sdks").splitlines() if line.strip()]
    if pinned not in installed:
        print(f"== FAILED: global.json pins the .NET SDK {pinned}, which is not installed (installed: {', '.join(installed) or 'none'}).")
        print(f"   Install SDK {pinned}, or move the pin to an installed SDK: {HOWTO}.")
        return 1

    bundled = run("dotnet", "msbuild", str(PROJECT), "-getProperty:BundledNETCoreAppPackageVersion").strip()
    lock = json.loads(LOCK.read_text(encoding="utf-8"))
    requested = next((p["requested"] for frameworks in lock["dependencies"].values()
                      for name, p in frameworks.items() if name == "Microsoft.NET.ILLink.Tasks"), "")
    locked = (re.search(r"[\d.]+", requested) or [""])[0]
    if bundled != locked:
        print(f"== FAILED: SDK {pinned} bundles runtime {bundled}, but the lock files were made with runtime {locked}"
              f" (Microsoft.NET.ILLink.Tasks in {LOCK.relative_to(ROOT).as_posix()}).")
        print(f"   A locked restore would fail with NU1004: {HOWTO}.")
        return 1

    print(f"SDK {pinned} (runtime {bundled}) matches global.json and the lock files.")
    return 0


if __name__ == "__main__":
    sys.exit(main())
