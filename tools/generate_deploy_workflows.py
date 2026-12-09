"""Generates .github/workflows/deploy-<service>.yml and deploy-migrations.yml (STAGE_4_PLAN 8.3).

Each workflow's path filter is computed from the project references, so a service redeploys whenever anything it is
built from changes: its host, every project it references (transitively), the shared build files, its module's SQL and
the delivery tooling. Run it after changing project references:

    python tools/generate_deploy_workflows.py

The architecture test DeployWorkflowTests fails if a workflow is out of date or a deployable project is not covered, and
the CI gate `tools/check.sh deploy-paths` (`--check`) fails on any difference, so a hand edit never survives CI. Never
edit the generated files: each starts with a "GENERATED FILE - DO NOT EDIT" header naming this command.
"""
import pathlib
import re
import sys

ROOT = pathlib.Path(__file__).resolve().parent.parent
WORKFLOWS = ROOT / ".github" / "workflows"

# Service name -> host project, and the module whose SQL the service's migrations run (None for the gateway).
SERVICES = {
    "gateway": ("src/Bootstrapper/SmartSpare.Gateway/SmartSpare.Gateway.csproj", None),
    "identity": ("src/Bootstrapper/Services/SmartSpare.Services.Identity/SmartSpare.Services.Identity.csproj", "identity"),
    "inventory": ("src/Bootstrapper/Services/SmartSpare.Services.Inventory/SmartSpare.Services.Inventory.csproj", "inventory"),
    "fleet": ("src/Bootstrapper/Services/SmartSpare.Services.Fleet/SmartSpare.Services.Fleet.csproj", "fleet"),
    "procurement": ("src/Bootstrapper/Services/SmartSpare.Services.Procurement/SmartSpare.Services.Procurement.csproj", "procurement"),
    "forecasting": ("src/Bootstrapper/Services/SmartSpare.Services.Forecasting/SmartSpare.Services.Forecasting.csproj", "forecasting"),
    "reporting": ("src/Bootstrapper/Services/SmartSpare.Services.Reporting/SmartSpare.Services.Reporting.csproj", "reporting"),
}
MIGRATIONS = "src/Bootstrapper/SmartSpare.MigrationRunner/SmartSpare.MigrationRunner.csproj"

SHARED = [
    "Directory.Build.props",
    # Not Directory.Packages.props (#444, STAGE_8_PLAN 15.43): a version change that reaches a service changes the lock files
    # of its projects (CI restores with --locked-mode), and those lie inside the paths below.
    "global.json",
    "src/Bootstrapper/Directory.Build.props",
    "tools/check.sh",
    "tools/build-images.sh",
    "tools/wait-for-ci.sh",
]


def references(project: pathlib.Path) -> set[pathlib.Path]:
    """The project and every project it references, transitively."""
    seen: set[pathlib.Path] = set()
    stack = [project.resolve()]
    while stack:
        current = stack.pop()
        if current in seen:
            continue
        seen.add(current)
        text = current.read_text(encoding="utf-8")
        for include in re.findall(r'<ProjectReference\s+Include="([^"]+)"', text):
            stack.append((current.parent / include.replace("\\", "/")).resolve())
        # Shared props of a folder (ServiceHost.cs, the services' references) count as part of the project.
        for props in current.parent.parents:
            candidate = props / "Directory.Build.props"
            if candidate.exists() and ROOT in candidate.parents:
                for include in re.findall(r'<ProjectReference\s+Include="([^"]+)"', candidate.read_text(encoding="utf-8")):
                    include = include.replace("$(MSBuildThisFileDirectory)", "").replace("\\", "/")
                    stack.append((candidate.parent / include).resolve())
    return seen


def relative(path: pathlib.Path) -> str:
    return path.relative_to(ROOT).as_posix()


def paths_for(project: str, extra: list[str]) -> list[str]:
    folders = {relative(p.parent) + "/**" for p in references(ROOT / project)}
    folder_props = set()
    for p in references(ROOT / project):
        for parent in p.parent.parents:
            if parent == ROOT:
                break
            if (parent / "Directory.Build.props").exists():
                folder_props.add(relative(parent / "Directory.Build.props"))
            if (parent / "ServiceHost.cs").exists():
                folder_props.add(relative(parent / "ServiceHost.cs"))
    return sorted(folders) + sorted(folder_props - set(SHARED)) + SHARED + extra


def render(name: str, title: str, paths: list[str], body: str) -> str:
    lines = "\n".join(f"      - '{p}'" for p in paths)
    return f"""# GENERATED FILE - DO NOT EDIT. Regenerate with: python tools/generate_deploy_workflows.py
# To change it, change the generator or the project references. CI regenerates every deploy workflow and fails on
# any difference (tools/check.sh deploy-paths, and the architecture test DeployWorkflowTests).
name: {title}

# STAGE_4_PLAN 8.3: runs on a push to main that changes anything this deployment is built from. Until the first
# deployment (stage 10, #85) only a manual run deploys: pushes skip the job unless the repository variable
# DEPLOY_ON_PUSH is 'true'.
on:
  push:
    branches: [main]
    paths:
{lines}
  # A manual run deploys main's head; the release deploy (release-deploy.yml, ADR 0009 amendment 6) passes the tagged commit
  # and the tag. It still runs on main (the production environment accepts main only) and refuses a commit not on main.
  workflow_dispatch:
    inputs:
      commit:
        description: Commit to deploy (default main's head); must be on main and green in CI
        type: string
        default: ''
      version:
        description: Version shown by the app (default the commit), e.g. the release tag
        type: string
        default: ''

permissions:
  contents: read
  id-token: write
  actions: read

concurrency:
  group: deploy-{name}
  cancel-in-progress: false

env:
  DOTNET_NOLOGO: true
  DOTNET_CLI_TELEMETRY_OPTOUT: true
  NUGET_PACKAGES: ${{{{ github.workspace }}}}/.nuget/packages

jobs:
  deploy:
    name: Deploy {name}
    if: github.event_name == 'workflow_dispatch' || vars.DEPLOY_ON_PUSH == 'true'
    runs-on: ubuntu-latest
    environment: production
    # Up to 80 minutes waiting for CI (the push run with the ablation takes about 35), then about 15 to deploy.
    timeout-minutes: 110
    env:
      DEPLOY_SHA: ${{{{ inputs.commit || github.sha }}}}
      DEPLOY_VERSION: ${{{{ inputs.version || inputs.commit || github.sha }}}}

    steps:
      - uses: actions/checkout@v7
        with:
          ref: ${{{{ env.DEPLOY_SHA }}}}
          fetch-depth: 0

      - name: Check that the commit is on main
        run: git merge-base --is-ancestor "$DEPLOY_SHA" origin/main

      # Nothing is deployed that failed CI (#63, #64): the deploy waits for this commit's green CI run on main instead of
      # re-running the gates in every deploy workflow (STAGE_8_PLAN 15.43, #444 item a).
      - name: Wait for this commit's green CI
        env:
          GH_TOKEN: ${{{{ github.token }}}}
        run: tools/wait-for-ci.sh "${{{{ env.DEPLOY_SHA }}}}" 80

      - uses: actions/setup-dotnet@v6
        with:
          global-json-file: global.json
          cache: true
          cache-dependency-path: '**/packages.lock.json'

      # OIDC with a federated credential: no long-lived secret in the repository (ADR 0009).
      - uses: azure/login@v3
        with:
          client-id: ${{{{ vars.AZURE_CLIENT_ID }}}}
          tenant-id: ${{{{ vars.AZURE_TENANT_ID }}}}
          subscription-id: ${{{{ vars.AZURE_SUBSCRIPTION_ID }}}}

      - name: Sign in to the registry
        run: az acr login --name "${{{{ vars.ACR_NAME }}}}"
{body}"""


def service_body(name: str, module: str | None) -> str:
    images = f"{name} migrations" if module else name
    migrate = f"""
      # ADR 0020: the Platform's and this module's migrations, with this commit's runner image, before the new revision.
      - name: Migrate {module}
        run: tools/run-migration-job.sh "${{{{ vars.RESOURCE_GROUP }}}}" "${{{{ vars.ACR_LOGIN_SERVER }}}}/smartspare/migrations:${{{{ env.DEPLOY_SHA }}}}" --module {module}
""" if module else ""
    return f"""
      - name: Build and push the images
        env:
          TAG: ${{{{ env.DEPLOY_SHA }}}}
          REGISTRY: ${{{{ vars.ACR_LOGIN_SERVER }}}}
        run: tools/build-images.sh {images}
{migrate}
      - name: Deploy the revision
        run: >-
          az containerapp update --name {name} --resource-group "${{{{ vars.RESOURCE_GROUP }}}}"
          --image "${{{{ vars.ACR_LOGIN_SERVER }}}}/smartspare/{name}:${{{{ env.DEPLOY_SHA }}}}"
          --set-env-vars "SMARTSPARE_VERSION=${{{{ env.DEPLOY_VERSION }}}}" "SMARTSPARE_COMMIT=${{{{ env.DEPLOY_SHA }}}}"
          "OTEL_RESOURCE_ATTRIBUTES=deployment.environment.name=prod,service.version=${{{{ env.DEPLOY_SHA }}}}"

      # Through the gateway, as a user would reach it (8.7): waits for the revision, retries the warm-up through a cold start
      # and the warm-up's rate limit (several deploys at once), and requires this app's own readiness, all within 10 minutes.
      # A revision that never becomes ready gets no traffic (single revision mode keeps the previous one) and fails here.
      - name: Smoke test
        run: tools/smoke-test.sh "${{{{ vars.RESOURCE_GROUP }}}}" {name} "${{{{ vars.GATEWAY_URL }}}}"

      # The app's cron and manual jobs run the same image (#423); they follow only a revision that passed the smoke test.
      - name: Move the jobs to the new image
        run: tools/update-jobs.sh "${{{{ vars.RESOURCE_GROUP }}}}" {name} "${{{{ vars.ACR_LOGIN_SERVER }}}}/smartspare/{name}:${{{{ env.DEPLOY_SHA }}}}"
"""


MIGRATIONS_BODY = """
      - name: Build and push the image
        env:
          TAG: ${{ env.DEPLOY_SHA }}
          REGISTRY: ${{ vars.ACR_LOGIN_SERVER }}
        run: tools/build-images.sh migrations

      # Every context in catalogue order (ADR 0020 §3): the first deployment, and changes to the runner or the Platform.
      - name: Migrate everything
        run: tools/run-migration-job.sh "${{ vars.RESOURCE_GROUP }}" "${{ vars.ACR_LOGIN_SERVER }}/smartspare/migrations:${{ env.DEPLOY_SHA }}"

      # The migrations and demo-refresh jobs keep this image for their next executions (#423; demo-refresh embeds the dataset).
      - name: Move the jobs to the new image
        run: tools/update-jobs.sh "${{ vars.RESOURCE_GROUP }}" migrations "${{ vars.ACR_LOGIN_SERVER }}/smartspare/migrations:${{ env.DEPLOY_SHA }}"
"""


def main() -> int:
    check = "--check" in sys.argv
    outputs: dict[pathlib.Path, str] = {}
    for name, (project, module) in SERVICES.items():
        extra = [f"db/sql/{module}/**", "tools/run-migration-job.sh"] if module else []
        extra += ["tools/smoke-test.sh", "tools/update-jobs.sh", f".github/workflows/deploy-{name}.yml"]
        outputs[WORKFLOWS / f"deploy-{name}.yml"] = render(name, f"Deploy {name}", paths_for(project, extra), service_body(name, module))
    outputs[WORKFLOWS / "deploy-migrations.yml"] = render(
        "migrations", "Deploy migrations",
        [relative((ROOT / MIGRATIONS).parent) + "/**", "src/Bootstrapper/SmartSpare.ModuleCatalog/**", "db/bootstrap/**",
         "db/sql/platform/**", "src/BuildingBlocks/SmartSpare.Infrastructure/Persistence/Platform/**",
         # The demo refresh (ADR 0032) runs from this image, which embeds the demo dataset and the seed snapshot.
         "db/testdata/T001__demo_dataset.sql", "db/testdata/T002__demo_decisions.sql", "db/demo/**"]
        + SHARED + ["tools/run-migration-job.sh", "tools/update-jobs.sh", ".github/workflows/deploy-migrations.yml"],
        MIGRATIONS_BODY)

    stale = []
    for path, content in outputs.items():
        if check:
            if not path.exists() or path.read_text(encoding="utf-8") != content:
                stale.append(path.name)
        else:
            path.write_text(content, encoding="utf-8", newline="\n")
    if stale:
        print("out of date: " + ", ".join(stale) + " (run python tools/generate_deploy_workflows.py)", file=sys.stderr)
        return 1
    print(("up to date: " if check else "wrote: ") + ", ".join(p.name for p in outputs))
    return 0


if __name__ == "__main__":
    sys.exit(main())
