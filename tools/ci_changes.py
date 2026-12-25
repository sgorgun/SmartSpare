"""Which CI jobs a change needs (owner, 6 December 2026): one table of path rules for every heavy job of ci.yml.

    python tools/ci_changes.py --base <sha> --event <github event>   writes "<job>=true|false" and "images=<names>" lines
    python tools/ci_changes.py --check                                fails if any tracked path matches no rule

Every tracked path must match at least one rule, so nothing escapes all checks; the "Forecasting changes" job runs the
check on every pull request. A rule names the ci.yml jobs it triggers, or another workflow that checks those files
(infra.yml, grafana.yml, shellcheck.yml). Shared files (this workflow, its actions, tools/check.sh, the build props,
global.json, this script) trigger every job. A push to main, the nightly schedule and a manual run trigger every job.
Images: only those of the services whose deploy path filters (tools/generate_deploy_workflows.py) match the change.
The ablation never runs on a pull request (push, nightly and manual runs only); the hyperparameter search runs only nightly
and on demand (ci.yml, STAGE_8_PLAN 15.43).

Package versions: Directory.Packages.props alone triggers only the build job. Every project but the AppHost has a lock file
and CI restores with --locked-mode, so a version change that reaches a project changes that project's packages.lock.json,
which maps like the project. A lock file of a test project triggers the build and the tests (and the E2E job for the E2E
project) only, never the backtest, the demo dataset or an image (STAGE_8_PLAN 15.43).
"""
import argparse
import importlib.util
import pathlib
import re
import subprocess
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent

JOBS = ["build", "integration", "database", "demo", "backtest", "ablation", "carparts", "e2e", "topology", "images", "docs"]
EVERYTHING = set(JOBS)
CODE = {"build", "integration"}

# The four modules whose screens and flows the E2E scenarios and the topology test exercise (Forecasting and Reporting have
# no scenario yet; 8k adds one for Forecasting, which then joins this list).
SCENARIO_MODULES = "Identity|Inventory|Fleet|Procurement"

# (pattern, jobs): a path triggers the union of the jobs of every rule it matches.
RULES: list[tuple[str, set[str]]] = [
    # Shared: everything.
    (r"^\.github/workflows/ci\.yml$|^\.github/actions/|^tools/check\.sh$|^tools/ci_changes\.py$|^tools/sdk_check\.py$"
     r"|^Directory\.Build\.props$|^Directory\.Build\.targets$|^global\.json$|^dotnet-tools\.json$"
     r"|^SmartSpare\.slnx$|^\.editorconfig$|^tests/Directory\.Build\.props$", EVERYTHING),

    # Documentation and repository metadata: the docs job (stale terms, relative links, YAML).
    (r"\.md$|^docs/|^db/ddl/|\.drawio$|^\.gitignore$|^\.gitattributes$|^\.gitleaksignore$|^\.env\.example$"
     r"|^tools/stale_terms\.allow$|^tools/check_stale_terms\.py$|^tools/(check_docs|quick_checks)\.py$|^tools/generate_(db_docs|editable_diagrams)\.py$"
     r"|^\.github/dependabot\.yml$|^docker-compose\.yml$|^infra/always-on-windows\.txt$|^infra/observability/", {"docs"}),
    (r"^\.github/workflows/(?!ci\.yml$).+\.yml$", {"docs"}),
    (r"^tools/deploy_changed\.py$", {"docs"}),   # the daily deploy (ADR 0009 amendment 6): run by daily-deploy.yml only
    (r"^\.github/workflows/deploy-.+\.yml$|^tools/generate_deploy_workflows\.py$", {"build"}),   # tools/check.sh deploy-paths
    (r"^\.jscpd\.json$", {"build"}),
    # The committed OpenAPI documents and the recorded examples they carry: ApiSpecificationFileTests (their drift against the
    # code) runs in the build job's tests.
    (r"^docs/api/(schemas|examples)/", {"build"}),
    (r"^tools/api_(examples|reference_check|mock_check)\.py$|^tools/api-mock\.sh$", {"docs"}),   # tools/check.sh docs: api_examples.py check
    (r"^Directory\.Packages\.props$", {"build"}),

    # Code: every source and test file builds and runs the unit and integration tests.
    (r"^src/|^tests/", CODE),
    (rf"^src/Modules/({SCENARIO_MODULES})/", {"e2e", "topology"}),
    (r"^src/Modules/[^/]+/[^/]+\.Contracts/", {"topology"}),
    (r"^src/Modules/[^/]+/[^/]+/Infrastructure/Persistence/", {"database", "demo"}),
    (r"^src/Modules/Forecasting/|^tests/SmartSpare\.Modules\.Forecasting\.IntegrationTests/", {"backtest"}),
    (r"^src/Web/|^src/Bootstrapper/SmartSpare\.Host/|^tests/SmartSpare\.E2E/", {"e2e"}),
    (r"^src/Bootstrapper/SmartSpare\.Gateway/|^src/BuildingBlocks/SmartSpare\.(Bff|ServiceDefaults)/|^src/Web/SmartSpare\.ApiContracts/",
     {"e2e", "topology"}),
    (r"^src/Bootstrapper/Services/|^src/BuildingBlocks/SmartSpare\.Infrastructure\.RabbitMq/|^tests/SmartSpare\.Topology\.Tests/",
     {"topology"}),
    (r"^src/Bootstrapper/SmartSpare\.(MigrationRunner|ModuleCatalog)/", {"database", "demo", "backtest", "e2e", "topology"}),
    (r"^src/BuildingBlocks/SmartSpare\.(Infrastructure|SharedKernel)/", {"database", "demo", "backtest", "e2e", "topology"}),

    # Database: SQL is embedded in the migrations, so it builds and runs every database-backed check.
    (r"^db/sql/|^db/bootstrap/", CODE | {"database", "demo"}),
    (rf"^db/sql/({SCENARIO_MODULES.lower()}|platform)/|^db/bootstrap/", {"e2e", "topology"}),
    (r"^db/sql/forecasting/", {"backtest"}),
    (r"^db/testdata/|^db/demo/", {"integration", "database", "demo", "backtest", "e2e"}),
    (r"^db/tests/|^db/baseline/|^db/scripts/", {"database"}),
    (r"^db/evaluation/", {"backtest", "docs"}),   # docs: tools/ml_figures.py --check draws from the recorded results

    # Tooling of the checks.
    (r"^tools/(verify_database\.sh|schema_diff\..+|upgrade_test\.sh|sql_manifest\.py|export_ddl\.sh)$", {"database"}),
    (r"^tools/demo_dates\.sh$|^tools/docker/", {"database", "demo", "integration"}),
    (r"^tools/(ml_backtest|eval_dataset)\.sh$", {"backtest"}),
    # The Car Parts check (ADR 0034 amendment 10): on a pull request only when it is touched; push, nightly and manual always.
    (r"^db/evaluation/CarParts/|^tools/carparts_backtest\.sh$"
     r"|^src/Modules/Forecasting/SmartSpare\.Modules\.Forecasting/Infrastructure/Ml/ExternalBacktest\.cs$"
     r"|^tests/SmartSpare\.Modules\.Forecasting\.IntegrationTests/CarPartsBacktestTests\.cs$", {"backtest", "carparts"}),
    (r"^tools/build-images\.sh$", {"images"}),
    (r"^tools/SmartSpare\.BrokerCheck/", {"build"}),
    (r"^tools/SmartSpare\.Simulation/", {"build"}),   # its unit tests; the simulation itself: inventory-simulation.yml, manual
    # The committed results of the full run: the unit tests compare the KPI cards and the document with them (#645).
    (r"^docs/ml/simulation/|^docs/ml/SIMULATION_RESULTS\.md$", {"build", "docs"}),
    (r"^tools/integration_shards\.py$", {"integration"}),
    (r"^tools/ml_figures\.py$", {"docs"}),
    (r"^tools/database_statistics\.py$", {"docs", "database"}),   # check_docs.py and verify_database.sh
    (r"^tools/ui_(screenshots|spec)\.py$", {"docs"}),   # ui-screenshots.yml against production; the spec PDF from docs/ui
    (r"^tools/wait-for-ci\.sh$|^tools/release-gate\.sh$", {"build"}),   # tools/check.sh deploy-paths; shellcheck

    (r"^tools/k6/|^tools/(test_)?demo_export\.py$", {"docs"}),   # the NFR01 load test: response-time.yml, manual; rehearsed locally (LOAD_TEST.md)

    # Checked by other workflows.
    (r"^infra/(main\.bicep|main\.prod\.bicepparam|modules/)", {"workflow:infra.yml"}),
    (r"^infra/grafana/|^infra/observability/(dashboards|grafana/provisioning/alerting)/", {"workflow:grafana.yml"}),
    (r"^tools/[a-z-]+\.sh$", {"workflow:shellcheck.yml"}),
]

COMPILED = [(re.compile(pattern), jobs) for pattern, jobs in RULES]

# A test project's lock file: only the build and the tests of that project's kind (see the docstring).
TEST_LOCK = re.compile(r"^tests/(?P<project>[^/]+)/packages\.lock\.json$")


def jobs_for(path: str) -> set[str]:
    if lock := TEST_LOCK.match(path):
        return CODE | ({"e2e"} if lock["project"] == "SmartSpare.E2E" else set())
    jobs: set[str] = set()
    for pattern, triggered in COMPILED:
        if pattern.search(path):
            jobs |= triggered
    return jobs


def glob_regex(glob: str) -> re.Pattern[str]:
    out = ""
    i = 0
    while i < len(glob):
        if glob.startswith("**", i):
            out += ".*"
            i += 2
        elif glob[i] == "*":
            out += "[^/]*"
            i += 1
        else:
            out += re.escape(glob[i])
            i += 1
    return re.compile("^" + out + "$")


def image_filters() -> dict[str, list[re.Pattern[str]]]:
    """Each image's paths, exactly as its deploy workflow filters them (tools/generate_deploy_workflows.py)."""
    spec = importlib.util.spec_from_file_location("deploy", ROOT / "tools" / "generate_deploy_workflows.py")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    filters = {name: [glob_regex(g) for g in module.paths_for(project, [f"db/sql/{sql}/**"] if sql else [])]
               for name, (project, sql) in module.SERVICES.items()}
    filters["migrations"] = [glob_regex(g) for g in module.paths_for(module.MIGRATIONS, ["db/sql/**", "db/bootstrap/**", "db/testdata/**", "db/demo/**"])]
    return filters


def tracked() -> list[str]:
    return subprocess.run(["git", "ls-files"], cwd=ROOT, check=True, capture_output=True, text=True).stdout.split()


def check() -> int:
    unmapped = [p for p in tracked() if not jobs_for(p)]
    if unmapped:
        print("These tracked paths match no rule of tools/ci_changes.py, so no check would see a change to them:")
        for p in unmapped:
            print("  " + p)
        return 1
    print(f"Every tracked path ({len(tracked())}) maps to at least one CI job or workflow.")
    return 0


def changed(base: str) -> list[str] | None:
    result = subprocess.run(["git", "diff", "--name-only", base, "HEAD"], cwd=ROOT, capture_output=True, text=True)
    return result.stdout.split() if result.returncode == 0 else None


def decide(paths: list[str] | None) -> tuple[set[str], str]:
    """The jobs to run and the images to build ("all", names, or empty) for these changed paths (None: everything)."""
    if paths is None:
        return set(EVERYTHING), "all"
    selected: set[str] = set()
    for p in paths:
        selected |= jobs_for(p) or EVERYTHING   # an unmapped path (the check fails too) runs everything
    selected.discard("ablation")   # never on a pull request (STAGE_8_PLAN 15.43)
    if any(jobs_for(p) >= EVERYTHING or p == "tools/build-images.sh" for p in paths):
        images = "all"
    else:
        filters = image_filters()
        images = " ".join(sorted(n for n, patterns in filters.items() if any(r.match(p) for p in paths for r in patterns)))
    selected.discard("images")
    if images:
        selected.add("images")
    return {j for j in selected if not j.startswith("workflow:")}, images


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--base", default="")
    parser.add_argument("--event", default="pull_request")
    parser.add_argument("--paths", nargs="*", help="decide for these paths instead of a diff (to try a rule)")
    args = parser.parse_args()
    if args.check:
        return check()

    if args.paths is not None:
        paths = args.paths
    else:
        paths = changed(args.base) if args.event == "pull_request" and args.base else None
    selected, images = decide(paths)
    for job in JOBS:
        print(f"{job}={'true' if job in selected else 'false'}")
    print(f"images_list={images}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
