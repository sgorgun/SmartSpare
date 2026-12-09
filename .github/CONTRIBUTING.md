# Contributing

SmartSpare follows **GitHub Flow**: `main` is always releasable and deployable; all work happens on short-lived branches and reaches `main` only through a pull request with a green CI.

## Branches

- `main` — protected. No direct pushes, no force pushes; changes arrive only by pull request.
- Work branches are created from the latest `main`, live for days rather than weeks, and are deleted after merge.

| Prefix | Use | Example |
|---|---|---|
| `feature/` | New functionality | `feature/stage-2-data-layer`, `feature/inventory-transfers` |
| `fix/` | Bug fixes | `fix/reservation-expiry` |
| `docs/` | Documentation only | `docs/adr-0011-caching` |
| `chore/` | Tooling, build, dependencies, CI | `chore/git-workflow` |
| `refactor/` | Code changes without behaviour change | `refactor/result-mapping` |

Large stages are split into several pull requests where possible (for example, one per module).

## Commits

Commit messages follow [Conventional Commits](https://www.conventionalcommits.org/):

```
<type>(<scope>): <imperative summary, max 72 chars>

<body: what and why, wrapped at 72 chars>
```

- **Types:** `feat`, `fix`, `docs`, `test`, `refactor`, `perf`, `build`, `ci`, `chore`.
- **Scopes:** a module (`inventory`, `fleet`, `procurement`, `forecasting`, `identity`, `reporting`) or an area (`host`, `kernel`, `infra`, `db`, `web`, `deps`).
- Examples: `feat(inventory): add transfer approval endpoint`, `fix(db): guard numeric cast in demand import`, `ci: cache NuGet packages by lock file`.
- One logical change per commit. Commits are authored by the configured git user only; no trailers.

## Pull requests

1. Update `main` and branch off: `git switch main && git pull && git switch -c feature/<name>`.
2. Commit, push and open a pull request into `main` (`gh pr create --fill`); open it as a draft while work is in progress.
3. Fill in the pull request template. The PR title follows the commit convention.
4. Every CI check must pass (the required checks below). Review the diff yourself before merging.
5. **Rebase and merge** (the only method; the branch is deleted automatically). Every commit lands on `main` as is, so each one is a clean, self-contained Conventional Commit that builds on its own; tidy fix-ups before merging. A branch behind `main` is updated first (`gh pr update-branch <n> --rebase`), and CI runs again.

**The `main` ruleset** (STAGE_8_PLAN 15.19 item 5) enforces this in the repository settings, for everyone including administrators:
- changes only through pull requests, merged by rebase only (squash and merge commits are off), review threads resolved;
- linear history, no force-push, no deletion of `main`;
- the branch up to date with `main`, and these checks green: **Build and test**, **Integration tests**, **Database checks**, **End-to-end smoke test**, **Topology test**, **Coverage report**, **Forecasting changes**, **Hyperparameter search at 2,000 SKUs**, **Forecast backtest at 2,000 SKUs**, **Demo dataset at full size on key dates** and **Container images**.

The hyperparameter search (about 55 minutes) **never runs on a pull request or a push**: only nightly (the full suite at 20:41 UTC) and on a manual run (`gh workflow run ci.yml --ref main`), owner, 7 December 2026 (STAGE_8_PLAN 15.43). Its required check is skipped, which counts as passed. The reasoning: the configuration is frozen (trial 21, ADR 0034 amendment 8), so the search only reports whether a better set appears, while the **Forecast backtest at 2,000 SKUs** runs on every pull request that can change training and reproduces every recorded figure and the model hash exactly. Before a release tag, `tools/release-gate.sh` must pass: it requires a green nightly or manual run with the search on the tagged commit. The ablation also stays off pull requests (push, nightly and manual runs); a pull request that changes the recorded figures re-records them from a manual run on its branch. A new CI job keeps its name stable and is added to the ruleset's required checks in the same change. The integration tests run in three shards from one build (`tools/integration_shards.py`): shards 1 and 2 take the host tests' collections 1–3 and 4–6, and shard 3 everything else, so a new test class always runs; locally `tools/check.sh integration` still runs them all, and `INTEGRATION_SHARD=<n>` runs one shard. The deploy workflows do not re-run the gates: each waits for its commit's green CI run on `main` (`tools/wait-for-ci.sh`) and deploys nothing otherwise.

Before pushing, run the same checks as CI. CI calls `tools/check.sh` step by step, so a green local run means a green CI run (Release configuration, coverage collected exactly as in CI):

```
tools/check.sh              # all steps, needs Docker: stale terms, deploy path filters, locked restore, vulnerable packages,
                            # build, format, check-model, tests, architecture tests in Debug, coverage gate,
                            # integration tests, database, schema diff against the V016 baseline
tools/check.sh quick        # about a minute, before every push: stale terms, generated workflows, the CI path map,
                            # links, whitespace format of changed C# files, schema_diff.allow entries for new SQL,
                            # the pinned SQL assertion count, shellcheck of changed scripts
tools/check.sh fast         # the steps without Docker (the CI "Build and test" job)
tools/check.sh build test   # selected steps
tools/check.sh e2e topology # optional, after a build: the Playwright smoke test and the services topology
                            # (gateway + services + PostgreSQL + RabbitMQ); CI runs each as its own job
```

Stage new files (`git add`) first: the stale-terms check scans tracked files only. On Windows, run the script in Git Bash.

**What CI runs on a pull request** depends on what it changes (`tools/ci_changes.py`): a documentation change runs the
docs job only; a code change runs the build, the unit and integration tests and the jobs whose inputs it touches (the
backtest for Forecasting, the end-to-end and topology tests for the scenario modules, the database checks for SQL and
migrations, the images of the changed services). A skipped job counts as passed. Shared files (the CI workflow and its
actions, `tools/check.sh`, the build props, `global.json`) start every job, and so do a push to `main`, the weekly schedule
and a manual run. Every tracked path must map to a job: add a rule to `tools/ci_changes.py` for a new kind of file.

**Coverage.** Two figures, both of business logic (#63): the **unit-test** coverage is the gate (`tools/check.sh coverage`, at least **77 %**, the `COVERAGE_THRESHOLD` default that CI uses, raised from 74 before the code freeze of 15 December 2026 (#63); it only ever goes up); **unit + integration** (`tools/check.sh coverage-combined`, after the integration step) is reported, not gated. CI shows both in the summary of the "Coverage report" job. A pull request that lowers the unit-test figure by more than 2 points explains why in its description, for example a handler that can only be tested against PostgreSQL.

**Memory.** Locally the script runs the test projects one at a time, with each project's test collections in series, so
at most one Testcontainers PostgreSQL runs at once (`CHECK_SEQUENTIAL=1`, the default unless `CI=true`). The same tests
run, just more slowly. CI keeps the parallel run; `CHECK_SEQUENTIAL=0 tools/check.sh` reproduces it locally if the
machine has the memory. After the `integration`, `database`, `e2e` and `topology` steps the script lists any container the tests
left behind (normally only Testcontainers' Ryuk reaper, which removes itself).

**Database changes (#152).** A SQL script in `db/sql/` that a merged migration runs is never edited, renamed or removed: an existing database has already run it and would never receive the change, or would fail later with a raw SQL error. A change becomes a new script and a new migration (`CREATE OR REPLACE`, `DROP ... IF EXISTS`, `ALTER ...`). `db/sql/applied.sha256` records the hash of every such script; after adding a script, run `python tools/sql_manifest.py` to append it. `AppliedMigrationScriptTests` (architecture tests) fails on a changed, removed or unlisted script and names the migration it belongs to.

## Releases

- Versions follow [Semantic Versioning](https://semver.org/). Until the defence the project stays in `0.x`; each completed stage of the work plan is a minor release (`v0.1.0` = skeleton, `v0.2.0` = data layer, …).
- A release is an annotated tag on `main` plus a GitHub Release with generated notes:

```
git switch main && git pull
tools/release-gate.sh            # a green nightly or manual CI run with the hyperparameter search on this commit
git tag -a v0.2.0 -m "Stage 2: data layer"
git push origin v0.2.0
gh release create v0.2.0 --generate-notes
```

- **Every release is deployed (owner, 8 December 2026; ADR 0009 amendment 6).** Publishing the release starts
  `release-deploy.yml`: the tagged commit goes to every service, changed or not, independent of `DEPLOY_ON_PUSH`. Each deploy
  smoke-tests its service, and the run ids are appended to the release notes. **The release counts as done only when that
  run is green.** Without a trigger (a release published by a token that starts no workflows), run it by hand:
  `gh workflow run release-deploy.yml --ref main -f tag=v0.9.0`. If it fails, fix forward or roll back to the previous tag
  ([DEPLOYMENT.md](../docs/operations/DEPLOYMENT.md)); the tag is never moved. The stage's release evidence (as on #329)
  names the release deploy run, and the app's footer and `GET /bff/version` show the tag.

## Updating the .NET SDK

`global.json` pins the SDK exactly (`rollForward: disable`; STAGE_9_PLAN 8, R6). The SDK adds implicit packages of its own
runtime version (Microsoft.NET.ILLink.Tasks, Microsoft.AspNetCore.App.Internal.Assets), and the lock files record them, so a
different SDK breaks the locked restore with NU1004. A new SDK (a servicing release, or an SDK the machine updated by itself)
is taken deliberately, in one pull request:

```
# install the new SDK (Visual Studio or https://dotnet.microsoft.com), then:
#   set "version" in global.json to it
dotnet restore SmartSpare.slnx --force-evaluate   # refreshes every packages.lock.json
python tools/sdk_check.py                        # the SDK is installed and matches the lock files
tools/check.sh restore build quick
```

The pull request holds `global.json` and the lock files only (the SDK's implicit packages change, nothing else), and its CI
installs exactly that SDK. `tools/check.sh restore` runs `tools/sdk_check.py` first, so a missing SDK or lock files made with
another runtime fail with a message that names both versions and points here, not with a restore error.

## Dependencies

Dependabot opens one grouped weekly pull request for all NuGet packages and one for GitHub Actions. **Version updates are paused until the defence on 16 February 2027** (`open-pull-requests-limit: 0`, owner, 9 December 2026; restored by #532); security updates keep coming and follow the rules below. A bump that changes only test or AppHost packages runs the build and the tests, never the backtest, the search, the demo dataset or a service deploy: `Directory.Packages.props` alone triggers only the build, and a lock file maps like its project (`tools/ci_changes.py`; the deploy filters follow the lock files, not the central version file). They follow the same rules: every required check green, then rebase and merge. Packages versioned with the runtime (`Microsoft.Extensions.*`, `Microsoft.AspNetCore.*`, EF Core, Npgsql) only get updates within the .NET 10 line (ADR 0007).

Dependabot updates the lock file of the project that references a package, but not the lock files of projects that depend on it, so CI fails at `dotnet restore --locked-mode` with NU1004. The refresh stays **manual, by decision of the product owner (#17)**: no GitHub App and no personal access token gets write access to the repository for it. The maintainer fixes it on the Dependabot branch, from their own account:

```
gh pr checkout <number>
dotnet restore SmartSpare.slnx --force-evaluate
git commit -am "build(deps): refresh lock files"
git push
```

The push comes from the maintainer's account on purpose: a push made with the workflow's `GITHUB_TOKEN` would not start CI again, and an App or token able to push would be a standing credential with write access. After the push, CI runs on the updated branch; merge when it is green.
