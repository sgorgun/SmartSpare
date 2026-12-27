# Infrastructure

Azure resources of SmartSpare in Bicep (ADR 0009 and its amendments, ADRs 0015–0020, STAGE_4_PLAN 8.5–8.8). The templates
deploy into the resource group `rg-smartspare-prod`, which the owner creates; the pipeline's identity holds Contributor on
that group only (ADR 0009 amendment 2).

| File | Contents |
|---|---|
| `main.bicep` | Resource-group scope: the platform, the apps and jobs (phase 2, `deployApps`) and the budget |
| `modules/platform.bicep` | One managed identity per app and job; ACR Basic; Key Vault (RBAC) with the gateway's Data Protection key; storage for the gateway's key ring; PostgreSQL 17 B1ms (TLS required, four allow-listed extensions); the Container Apps environment (Consumption, no Log Analytics) |
| `modules/apps.bicep` | The gateway (external ingress, 0–3 replicas on HTTP concurrency) and six services (internal ingress, 0–1 replicas), 0.25 vCPU / 0.5 GiB; the KEDA queue rule for the consumers Inventory, Fleet and Forecasting (F29); the `migrations` job; the production cron jobs; the manual `demo-refresh` and `demo-decisions` jobs; the `broker-metrics` job (`deployBrokerMetricsJob`, on in production since O7, STAGE_10_PLAN R9) |
| `modules/budget.bicep` | The €40 monthly budget with alerts at 50, 80 and 100 % and at a 100 % forecast |
| `always-on-windows.txt` | The days on which the gateway and Identity keep one replica running (ADR 0009 amendment 3) |
| `main.prod.bicepparam` | Production parameters; the image tag, the admin password, the budget address and the phase come from the environment |
| `observability/` | Dashboards, alert rules and the local Grafana stack (its own README) |

## Network

| Resource | Reachable from | Port | Protection |
|---|---|---|---|
| Gateway (`gateway`) | the internet, external ingress | 443 (HTTP on 80 redirects to HTTPS) | TLS at the ingress; cookie authentication, antiforgery, rate limiting (ADR 0016) |
| Services (`identity` … `reporting`) | the environment only, internal ingress | 443 inside the environment | the gateway's 2-minute internal token (ADR 0016); never routed from the internet |
| Jobs | nothing: they make outbound connections only | — | — |
| PostgreSQL (`psql-smartspare-prod`) | public endpoint, firewall rule "Allow Azure services" (0.0.0.0) | 5432 | TLS required (`require_secure_transport`), verified by the clients (`SSL Mode=VerifyFull`); one login per service with its own password in Key Vault; the admin login only in the migrations job's bootstrap |
| Key Vault (`kv-smartspare-prod`) | public endpoint | 443 | RBAC: the apps' managed identities read secrets (Key Vault Secrets User); the owner writes them (Key Vault Secrets Officer) |
| Storage (`stsmartspareprod`) | public endpoint, no anonymous access, no shared keys | 443 | the gateway's identity only (Storage Blob Data Contributor on the key-ring container) |
| Registry (`acrsmartspareprod`) | public endpoint, admin user off | 443 | the apps' identities pull (AcrPull); the pipeline pushes |

Why the database has the "Allow Azure services" rule, what it admits and the upgrade path (private access in a virtual
network, about €24 a month more): ADR 0009 amendment 2.

## Secrets

Every secret is in Key Vault, written by the owner with `tools/azure-secrets.sh` (no value is printed or passed on a command
line); the apps read them as Key Vault references with their own identities.

| Secret | Value | Read by |
|---|---|---|
| `db-identity` … `db-forecasting`, `db-reporting` | connection string of each service's login (`smartspare_identity` …; Reporting uses `smartspare_reporting`) | the service and its cron jobs |
| `db-migrator` | connection string of `smartspare_migrator` | the `migrations`, `demo-refresh` and `demo-decisions` jobs |
| `db-admin`, `pwd-<login>` | the server admin's connection and the password of every login | the `migrations` job's bootstrap only |
| `messaging`, `rabbitmq-management` | CloudAMQP's AMQPS URL and management URL with the vhost (KEDA http mode, BROKER.md) | services, cron jobs, `demo-refresh` |
| `internal-token-signing-key`, `internal-token-jwks` | the gateway's ES256 key (PEM) and its public JWKS (ADR 0016) | the gateway; the services and jobs |
| `otlp-endpoint`, `otlp-headers` | Grafana Cloud's OTLP gateway and its `Authorization` header | every app and job |
| `demo-user-password`, `superadmin-password` | the demo users' passwords (ADR 0032) | `demo-refresh` only |

## Scheduled jobs (UTC)

| Job | Image, `--job` | Schedule |
|---|---|---|
| `inventory-reservation-expiry` | inventory, `inventory.reservation-expiry` | every 15 minutes |
| `inventory-demand-publish` | inventory, `inventory.demand-publish` | every 15 minutes (at 5, 20, 35, 50) |
| `outbox-retention-<service>` | identity, inventory, fleet, procurement, forecasting, `outbox-retention` | daily 03:30–03:34 |
| `reporting-audit-purge` | reporting, `reporting.audit-purge` | daily 04:00 |
| `procurement-lead-time-publish` | procurement, `procurement.lead-time-publish` | daily 02:45 |
| `forecasting-train` | forecasting, `forecasting.train` (2 vCPU, 4 GiB) | Sunday 03:00 |
| `forecasting-forecast-run` | forecasting, `forecasting.forecast-run` | Monday 05:00 |
| `broker-metrics` | reporting, `reporting.broker-metrics` | every 15 minutes |
| `demo-refresh` | migrations, `refresh-demo-data --parts 2000 --confirm` | manual only |
| `demo-decisions` | migrations, `demo-decisions --confirm` (after the refresh and the forecasting pipeline, #454) | manual only |
| `migrations` | migrations, `migrate [--module <name>]` | manual, by the deploy workflows |

`run-job.yml` starts any of them by hand and waits for the result.

## First deployment, from zero

Steps marked **owner** run in the owner's terminal (`az`, `gh`) or the portal; the others are workflow runs. Placeholders in
`<angle brackets>`; never paste a secret into a chat or an issue.

In Git Bash on Windows, run `export MSYS_NO_PATHCONV=1` first for any `az` command typed by hand: Git Bash converts
arguments that start with `/` (the resource IDs passed to `--scope`) into Windows paths. The two scripts handle it themselves.

1. **Owner: providers, resource group, the pipeline's identity and GitHub, in one run** (`tools/azure-bootstrap.sh`, Git
   Bash, from the repository folder):

   ```bash
   az login
   gh auth login        # as sgorgun, if not signed in yet
   tools/azure-bootstrap.sh "<subscription name>"
   ```

   It prints the az account, the subscription and the gh account by name and stops unless az is on the named subscription
   and gh is signed in as sgorgun. Then it registers the resource providers and creates `rg-smartspare-prod` in North Europe
   with its tags; creates the app registration `smartspare-github-deploy`, its service principal and the federated
   credential for the environment `production` (subject in GitHub's immutable format,
   `repo:sgorgun@<owner id>/SmartSpare@<repo id>:environment:production`, read from the repository's OIDC setting), and assigns Contributor and the constrained Role Based
   Access Control Administrator (the four roles the templates assign, service principals only) on the group; and
   creates the GitHub environment `production`, the variables `AZURE_CLIENT_ID`, `AZURE_TENANT_ID`, `AZURE_SUBSCRIPTION_ID`,
   `RESOURCE_GROUP` and `BUDGET_EMAIL` (asked at a prompt) and the secret `POSTGRES_ADMIN_PASSWORD` (hidden input; keep it,
   `tools/azure-secrets.sh` asks for it again). It ends with a checklist and fails if any item is missing. Safe to
   run again: what exists and is right is kept, what is wrong is fixed; another role held by the identity, or the group in
   another region, is reported for the owner to remove. It sets `MSYS_NO_PATHCONV=1` itself and prints no ID or secret.

2. **Phase 1, the platform:** `gh workflow run infra.yml -f mode=deploy -f phase=platform`. Then set `ACR_NAME`
   (`acrsmartspareprod`) and `ACR_LOGIN_SERVER` (`acrsmartspareprod.azurecr.io`).

3. **Owner: the secrets.**

   ```bash
   export MSYS_NO_PATHCONV=1   # az on Windows also ends its output with CR, hence tr
   VAULT=$(az keyvault show --name kv-smartspare-prod --query id --output tsv | tr -d '\r')
   az role assignment create --assignee-object-id "$(az ad signed-in-user show --query id --output tsv | tr -d '\r')" \
     --assignee-principal-type User --role "Key Vault Secrets Officer" --scope "$VAULT"
   tools/azure-secrets.sh rg-smartspare-prod
   ```

4. **The images:** `gh workflow run images.yml` (every image at the commit).
5. **Phase 2, the apps and jobs:** `gh workflow run infra.yml -f mode=deploy -f phase=apps` (same commit as step 4). It sets
   `SMARTSPARE_VERSION` (the release tag at the commit, otherwise the commit) and `SMARTSPARE_COMMIT` on every app, as the
   deploy workflows do, so `GET /bff/version` stays right after an infrastructure deploy (STAGE_10_PLAN R11). Set
   `GATEWAY_URL` from the deployment's output.
6. **The database:** `gh workflow run deploy-migrations.yml` (the first run bootstraps the logins and migrates every module).
7. **The services:** each `deploy-<service>.yml` (build, migrate the module, roll out, move the service's jobs to the new
   image, smoke test through `/warmup`).
8. **Demo data and the first forecast:** `run-job.yml` with `demo-refresh`, then `inventory-demand-publish` (the dataset
    does not fill Forecasting's demand copy; the job sends it as events), then `demand-copies.yml -f wait=900` (until
    the copy matches what Inventory published, STAGE_10_PLAN R14), then `forecasting-train`, then
    `forecasting-forecast-run`, then `demo-decisions` (the demo users decide the run's proposals, #454).
9. **Check:** the gateway URL answers, sign-in works, every module's page opens, a forecast run succeeds, and every cron job
    has a successful execution.

`DEPLOY_ON_PUSH=true` then deploys every push to `main`; `DB_SCHEDULE_ENABLED` stays off (the database must stay reachable).

## Cold start and the always-on windows

Every app scales to zero. Measured on the first deployment, after about 40 minutes without traffic (ADR 0009 amendment 3):

| Step | Cold | Warm |
|---|---|---|
| First page (gateway from zero) | 26.4 s | 0.2 s |
| Sign-in (Identity from zero) | 29.2 s | 2.1 s |
| `/warmup` (all seven apps from zero) | 47 s | 0.2 s |

On the days in `always-on-windows.txt` (10–23 December 2026, 8–9 January and 1–6 February 2027) the gateway and Identity keep one
replica (`minReplicas: 1`, about €0.36 a day); on other days run `warm-up.yml` before a demo.

- **Schedule:** `always-on.yml` applies the windows once a day, from the first of six scheduled runs (00:17 to 19:47 UTC)
  that succeeds; every phase-2 deployment applies them too (`alwaysOn`). The watchdog and the fallbacks are in
  [SCHEDULES.md](../docs/operations/SCHEDULES.md).
- **Switch by hand:** `gh workflow run always-on.yml -f mode=on` (or `off`); it holds until the next day's scheduled run, which
  applies the windows again. `-f mode=auto` applies the windows at once.

## Cost control and teardown

The €40 budget alerts the owner at 50, 80 and 100 % and at a 100 % forecast (NFR07's €35 holds for a month without an
always-on window). `registry-cleanup.yml` keeps the registry small (weekly; every image in use plus the newest five tags).
To remove every paid resource after the review, stop the deploys on push first:

```bash
gh variable set DEPLOY_ON_PUSH -R sgorgun/SmartSpare --body false
az group delete --name rg-smartspare-prod --yes
```

Key Vault has purge protection: the deleted vault stays soft-deleted for 7 days at no charge and is then removed; its name
cannot be reused until then.

**After the review window (24 December), before a teardown or a redeploy:** the weekly forecast run was paused for the
window ([SCHEDULES.md](../docs/operations/SCHEDULES.md#the-review-window-pause-of-the-forecast-run)). Resume it and run it
once, so "Weekly forecast run missing" stays quiet after its silence ends:

```bash
gh workflow run forecast-run-schedule.yml --ref main -f action=resume
gh workflow run run-job.yml --ref main -f job=forecasting-forecast-run
```

A redeploy from zero needs neither: Bicep creates the job with its weekly schedule.

**Scheduled workflows before the key dates.** GitHub disables a public repository's scheduled workflows after 60 days
without activity in the repository. Before the pre-defence (9 January 2027) and the defence (1–6 February 2027), after a
teardown or a redeploy too, check that `always-on.yml` (the always-on windows of those days), `registry-cleanup.yml`, `CI`
(its weekly full run) and `db-schedule.yml` are enabled, and re-enable any that is not:

```bash
gh workflow list -R sgorgun/SmartSpare --all          # the state column must say "active"
gh workflow enable always-on.yml -R sgorgun/SmartSpare   # likewise registry-cleanup.yml, ci.yml, db-schedule.yml
```

`always-on.yml` must have run on the morning of each window (its run list); `gh workflow run always-on.yml -f mode=auto`
applies the windows at once if it did not.

Validate the templates locally with `az bicep build --file infra/main.bicep` and `az bicep lint --file infra/main.bicep`.

## Provider mapping (portability, #21)

The business code is provider-neutral, and the architecture test `EvolvabilityTests` keeps it so: no module (implementation or
Contracts) references an `Azure.*`, `Microsoft.Azure.*`, AWS or Google Cloud SDK. The only Azure SDK use is the gateway's
Data Protection key ring (`Azure.Extensions.AspNetCore.DataProtection.Blobs` and `.Keys`, `Azure.Identity`), plugged in by
configuration in `SmartSpare.Gateway`. Everything else reaches the platform through configuration, environment variables
and open protocols. Moving to another provider changes `infra/`, the workflows and the gateway's key-ring wiring, not the
modules.

| Concern | Azure today | AWS | Google Cloud | On-premises / Kubernetes |
|---|---|---|---|---|
| Compute (gateway, six services, cron and manual jobs, scale to zero) | Container Apps and Container Apps jobs | ECS on Fargate (scheduled tasks), or App Runner | Cloud Run services and jobs | Kubernetes Deployments and CronJobs (KEDA for scale to zero) |
| PostgreSQL 17 | Flexible Server | RDS for PostgreSQL | Cloud SQL for PostgreSQL | PostgreSQL (operator or VM) |
| Object storage (the gateway's key ring) | Blob Storage | S3 | Cloud Storage | MinIO or a file system shared by the replicas |
| Key protection and secrets | Key Vault (key-ring key, secrets as Container Apps secrets) | KMS and Secrets Manager | Cloud KMS and Secret Manager | HashiCorp Vault or Kubernetes Secrets |
| Event transport | RabbitMQ on CloudAMQP (provider-neutral) | Amazon MQ for RabbitMQ, or CloudAMQP | CloudAMQP or self-hosted RabbitMQ | RabbitMQ |
| Telemetry | OTLP to Grafana Cloud (provider-neutral) | the same, or ADOT to CloudWatch and X-Ray | the same, or Cloud Operations | the self-hosted Grafana stack of `--topology services` |
| Container registry | Azure Container Registry | ECR | Artifact Registry | Harbor or any OCI registry |
| CI sign-in without long-lived secrets | GitHub OIDC with a federated credential | GitHub OIDC with an IAM role | Workload Identity Federation | the cluster's service account or a deploy token |
| Workload identity (database and Key Vault access) | Managed Identity | IAM roles for tasks | service accounts | Kubernetes service accounts |

What is deliberately not abstracted:
- **File storage.** No module stores files: imports are read in the request, and trained models are kept in the database
  (ADR 0034 amendment 4). So the `IFileStorage` interface #21 proposed is not needed; it would be introduced with the first
  module that stores a file.
- **Secrets.** They are read only through `IConfiguration`: Key Vault references in Azure, user-secrets locally,
  environment variables elsewhere.
- **Kubernetes packaging** (a Helm chart) is future work (#23).
