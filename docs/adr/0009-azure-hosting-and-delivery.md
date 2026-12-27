# ADR 0009: Azure hosting and delivery

- Status: Accepted, amended by [ADR 0015](0015-deployment-topology-microservices-behind-yarp-gateway.md), [ADR 0017](0017-rabbitmq-integration-event-transport.md) and [ADR 0018](0018-observability-with-the-grafana-stack.md) (2026-11-24), by [ADR 0020](0020-database-migrations-through-the-migration-runner-job.md) (2026-11-25), and by [ADR 0022](0022-azure-region-north-europe.md) (region North Europe, 2026-11-25); amendment 2 (2026-12-05): least privilege, the database's network, the first deployment; amendment 5 (2026-12-08): the wake-up starts on the sign-in page; amendment 7 (2026-12-27): the new pre-defence and defence windows
- Date: 2026-11-16

## Context

The system is deployed to Microsoft Azure and must be able to move to microservices later.

## Decision

Ship container images from day one. Production, since the amendment below:
- Azure Container Apps, with one app per service plus the gateway;
- PostgreSQL Flexible Server 17 (Burstable), Blob Storage, Key Vault and Azure Container Registry;
- CloudAMQP (free shared RabbitMQ) and Grafana Cloud Free for messaging and observability; every app scales to zero;
- one Managed Identity and database login per service.

The original plan (App Service with one container, and Application Insights) is superseded; see the amendment. Infrastructure in Bicep (`infra/`), CI/CD with GitHub Actions signing in via OIDC, database migrations as a MigrationRunner Container Apps job started by the pipeline (ADR 0020). Background jobs are multi-instance safe (Quartz clustered, `SKIP LOCKED`). .NET Aspire is used for local development only.

## Consequences

- No long-lived secrets in CI or configuration.
- Each service has its own image and Container Apps revision.
- Bicep templates must be maintained alongside the code.

## Amendment (2026-11-24)

**Hosting choice for the services topology** ([ADR 0015](0015-deployment-topology-microservices-behind-yarp-gateway.md)): seven .NET services (gateway + six modules), RabbitMQ ([ADR 0017](0017-rabbitmq-integration-event-transport.md)) and the observability stack ([ADR 0018](0018-observability-with-the-grafana-stack.md)). Checked against the official documentation on 24 November 2026:

| Criterion | App Service (Linux) | Azure Container Apps |
|---|---|---|
| Non-HTTP workloads (AMQP broker) | Not possible: "only supports HTTP and HTTPS", one exposed port per app ([considerations](https://learn.microsoft.com/azure/architecture/guide/container-service-general-considerations), [custom containers](https://learn.microsoft.com/azure/app-service/configure-custom-container)) | Internal TCP ingress between apps without a custom VNet; external TCP needs a VNet ([ingress](https://learn.microsoft.com/azure/container-apps/ingress-overview)) |
| Service-to-service calls | No built-in discovery | Internal ingress, discovery by app name `http://<app>` ([connect apps](https://learn.microsoft.com/azure/container-apps/connect-apps)) |
| Seven independently deployed apps | One plan can host several apps on the same VMs. B1: up to 8 apps, about EUR 12/month per plan ([hosting plans](https://learn.microsoft.com/azure/app-service/overview-hosting-plans); price from the Azure Retail Prices API) | One app per service, each with its own revisions and scale rules, in a workload profiles (v2) environment with the Consumption profile ([environment types](https://learn.microsoft.com/azure/container-apps/structure)) |
| Scaling and idle cost | Fixed plan cost, no scale to zero | Scale to zero costs nothing. Monthly free grant per subscription: 180,000 vCPU-s, 360,000 GiB-s and 2 M requests. One always-on 0.25 vCPU / 0.5 GiB replica costs about $8/month idle and up to about $28/month active ([billing](https://learn.microsoft.com/azure/container-apps/billing)) |
| Scheduled jobs (ML training) | WebJobs | Container Apps jobs with cron schedules ([jobs](https://learn.microsoft.com/azure/container-apps/jobs)) |
| Secrets and images | Key Vault references, managed identity | Key Vault secret references and ACR pull with managed identity ([secrets](https://learn.microsoft.com/azure/container-apps/manage-secrets), [image pull](https://learn.microsoft.com/azure/container-apps/managed-identity-image-pull)) |
| Stateful workloads | Not intended | "Designed for stateless workloads"; persistent data only on Azure Files mounts ([reliability](https://learn.microsoft.com/azure/reliability/reliability-container-apps), [storage](https://learn.microsoft.com/azure/container-apps/storage-mounts)) |

**Choice: Azure Container Apps** for the gateway and the six services. One workload profiles environment with the Consumption profile; internal ingress for the services, external HTTPS ingress only for the gateway. App Service is rejected: it can't host a broker and has no internal service discovery. Its low fixed price was its only advantage.

**Managed free tiers instead of self-hosting** (product owner, 24 November 2026; resolves #66):

| Concern | Production service | Why |
|---|---|---|
| Message broker | **CloudAMQP "Little Lemur"** (free, shared RabbitMQ broker) | Real AMQP 0-9-1 RabbitMQ at no cost. Limits and how the design fits them: [ADR 0017](0017-rabbitmq-integration-event-transport.md) §4. Fallback if a limit is hit: "Tough Tiger", the paid shared plan ($19/month, 10 M messages, 100 connections, 1,000 queues; [plans](https://www.cloudamqp.com/plans.html)). |
| Metrics, logs, traces, dashboards, alerting | **Grafana Cloud Free** (Prometheus-compatible metrics, Loki, Tempo, Grafana) fed by OTLP | The same open stack, managed and free. Limits: [ADR 0018](0018-observability-with-the-grafana-stack.md) §5. |

Locally, Aspire runs RabbitMQ and Prometheus, Loki, Tempo and Grafana as containers. The self-hosted setup is still shown and tested; only production uses the managed tiers.

**Scale to zero, including the gateway.** Every Container App has `minReplicas: 0`:
- The gateway and the services scale on HTTP (default rule).
- Consuming services also scale on their RabbitMQ queues (KEDA `rabbitmq` scaler as a custom rule; polling interval 30 s, cool-down 300 s before going back to zero; [scale rules](https://learn.microsoft.com/azure/container-apps/scale-app)).
- Scheduled work runs as Container Apps jobs with cron triggers, because Quartz doesn't run while an app is at zero: reservation expiry, mart refresh, audit purge, ML training.

**Cold start:** the first request after an idle period waits while the image is pulled and .NET starts ([reducing cold-start time](https://learn.microsoft.com/azure/container-apps/cold-start)). It goes first to the gateway and then to the service it calls, so it can take seconds to tens of seconds. Mitigations:
- small images, with ACR in the same region;
- liveness probes that tolerate start-up;
- **warm-up before demos and the defence:** a GitHub Actions workflow `warm-up.yml` (manual `workflow_dispatch`, plus a weekly cron) calls the gateway's anonymous, rate-limited `GET /warmup`. The gateway calls `/health/ready` on each service over internal ingress, which wakes every app. It is run manually 15 minutes before the defence. The weekly run also keeps the CloudAMQP instance and its queues from being removed as idle (ADR 0017 §4).
- The UI shows a loading state instead of an error while a cold start is in progress.

**Monthly cost estimate (dev/demo environment, West Europe, EUR; the environment is in North Europe since [ADR 0022](0022-azure-region-north-europe.md), whose prices are lower, so this is an upper bound).** Unit prices are from the [Azure Retail Prices API](https://prices.azure.com/api/retail/prices), retrieved 24 November 2026; 730 h per month.

| Item | Size | Unit price | Monthly | Pricing page |
|---|---|---|---|---|
| Container Apps (gateway + 6 services + jobs) | 0.25 vCPU / 0.5 GiB per replica, scale to zero | Free grant per subscription per month: 180,000 vCPU-s, 360,000 GiB-s, 2 M requests ([billing](https://learn.microsoft.com/azure/container-apps/billing)) | **€0** within the grant (about 200 replica-hours a month at this size) | [Container Apps pricing](https://azure.microsoft.com/pricing/details/container-apps/) |
| Container Apps environment logs | Logs destination "Don't save logs"; telemetry goes to Grafana Cloud | — | **€0** (no Log Analytics workspace; [log options](https://learn.microsoft.com/azure/container-apps/log-options)) | — |
| PostgreSQL Flexible Server | Burstable B1ms (1 vCore, 2 GiB) | €0.0179 / hour | **€13.07** | [PostgreSQL pricing](https://azure.microsoft.com/pricing/details/postgresql/flexible-server/) |
| PostgreSQL storage | 32 GiB (smallest size; [compute options](https://learn.microsoft.com/azure/postgresql/compute-storage/concepts-compute)) | €0.1229 / GB-month | **€3.93** | same |
| PostgreSQL backup storage | 7-day retention of a small database | €0.0925 / GB-month | **< €1** | same |
| Azure Container Registry | Basic | €0.1496 / day | **€4.55** | [ACR pricing](https://azure.microsoft.com/pricing/details/container-registry/) |
| Key Vault | Standard, operations only | €0.0269 / 10,000 operations | **< €0.10** | [Key Vault pricing](https://azure.microsoft.com/pricing/details/key-vault/) |
| Blob Storage | Hot LRS, a few GB (imports, ML models, gateway key ring) | €0.0162–0.0176 / GB-month | **< €0.20** | [Blob pricing](https://azure.microsoft.com/pricing/details/storage/blobs/) |
| CloudAMQP | Little Lemur | free | **€0** | [CloudAMQP plans](https://www.cloudamqp.com/plans.html) |
| Grafana Cloud | Free | free | **€0** | [Grafana pricing](https://grafana.com/pricing/) |
| **Total** | | | **≈ €22–23** | |

**Fit with NFR07 (≤ €35/month):** the estimate leaves about €12 of headroom. It assumes:
- Container Apps usage stays within the free grant; the demo and defence pattern of a few hours a day fits it;
- the free tiers' limits hold.

Above the grant, an active 0.25 vCPU / 0.5 GiB replica costs about $0.03 per hour (billing page rates). The first triggers to watch are the PostgreSQL connection limit (B1ms: 35 user connections, [limits](https://learn.microsoft.com/azure/postgresql/configure-maintain/concepts-limits)) and CloudAMQP's quotas. The Azure for Students credit ($100 for 12 months) alone does not cover the PostgreSQL and ACR baseline for a full year.

**PostgreSQL connections:** B1ms allows 35 user connections. Each service sets `Maximum Pool Size=4` and `maxReplicas: 1` in the dev/demo environment, so six services use at most 24, leaving room for jobs and the migrator. More replicas need B2s (414 user connections) or a connection pooler.

**Rejected: a self-hosted "stateful host" VM** for RabbitMQ and the Grafana stack. It would give local-disk semantics, which RabbitMQ and Prometheus prefer and Container Apps' Azure Files mounts lack. The VM is rejected on **cost against the €35/month target**: a B2s Linux VM alone costs €0.0431/hour, about €31.46/month before its managed disk. That is almost the whole budget, and it would run whether or not anyone uses the system. It would also add patching and backups. A B1ms VM (€0.0215/hour) is too small (2 GiB) for RabbitMQ plus four observability components.

**Telemetry:** OpenTelemetry → Grafana Cloud ([ADR 0018](0018-observability-with-the-grafana-stack.md)) replaces Application Insights as the primary target.

## Amendment (2026-11-25): migrations

[ADR 0020](0020-database-migrations-through-the-migration-runner-job.md) replaces "EF migration bundle as a pipeline step" with the MigrationRunner image run as a manual Container Apps job before each service's new revision: one tested program for bootstrap, catalogue order and migrations, a `--module` filter for per-service deployments, and no database access from GitHub runners. The comparison is in [STAGE_4_PLAN.md](../stage-4/STAGE_4_PLAN.md), section 8.4.

## Amendment 2 (2026-12-05): least privilege, the database's network, the first deployment

The product owner's conditions for the first deployment (STAGE_8_PLAN 15.29, 15.30):

1. **Least privilege for the pipeline.** The owner creates the resource group `rg-smartspare-prod` and registers the resource
   providers; the templates deploy into that group (`targetScope = 'resourceGroup'`). The pipeline's identity (OIDC, no secret)
   holds **Contributor on that group only**, plus **Role Based Access Control Administrator on that group**, constrained by a
   condition to the four roles the templates assign (AcrPull, Key Vault Secrets User, Key Vault Crypto Service Encryption User,
   Storage Blob Data Contributor) and to service principals. Nothing in the pipeline holds a subscription-wide role; the budget
   is scoped to the resource group. The owner takes the Key Vault Secrets Officer role on the vault and writes every secret with
   `tools/azure-secrets.sh`, which prints no value.
2. **The database's network: public access with the "Allow Azure services" rule (0.0.0.0).** A Container Apps environment
   without its own virtual network has no fixed outbound address (Microsoft: outbound IPs "might change over time"), so an IP
   allow-list cannot be kept. The rule admits connections from the services of any Azure subscription, not only ours. In front
   of the data stand: TLS required by the server (`require_secure_transport`) and verified by the clients (`SSL Mode=VerifyFull`),
   one login per service with its own generated password in Key Vault, and no app using the admin login (only the migrations
   job's bootstrap reads it). **Upgrade path:** private access, with the environment in a virtual network and the server in a
   delegated subnet without a public endpoint, about EUR 24 a month more (the environment's load balancer and its two public
   IPs). Rejected for now on cost, against the EUR 35 budget; a NAT gateway with a fixed outbound IP (about EUR 58 more) too.
   Key Vault stays reachable publicly, protected by RBAC: only the apps' managed identities read secrets.
3. **Two phases.** The first deployment creates the platform and the budget (`deployApps = false`), then the owner writes the
   secrets and `images.yml` pushes every image, then the apps and jobs follow (`deployApps = true`): an app cannot start
   without its image and its Key Vault references.
4. **The production cron jobs ship with it** (#85): reservation expiry and the demand publication every 15 minutes, outbox
   retention per service daily, the audit purge and the lead-time publication daily, the training and the forecast run weekly;
   and the manual demo-refresh job (ADR 0032), the only one with the demo flag.
5. **The budget covers the month of the deployment** (start 2026-12-01; it had been set to 2027-01-01, so no alert would have
   fired in December). EUR 35 a month, alerts at 50, 80 and 100 % and at a 100 % forecast. After the review, deleting
   `rg-smartspare-prod` removes every paid resource.
6. **The gateway scales out to three replicas** on HTTP load (10 concurrent requests per replica); the services stay at 0-1.
   The gateway holds no database connection, so B1ms's 35 connections are untouched, and its Data Protection key ring is in
   Blob Storage, so every replica reads every cookie and antiforgery token. The sign-in and API rate limits are in memory per
   replica, so at three replicas a client can get up to three times the limit; the account lockout is in the Identity module's
   database and holds across replicas. A load test far above the demo's traffic stays inside the monthly free grant
   (0.25 vCPU per replica: ten minutes at three replicas is 450 vCPU-seconds of the 180,000 free).


## Amendment 3 (2026-12-05): always on in the review and defence windows, budget EUR 40

**Measured cold start** (first deployment, North Europe, every app at 0.25 vCPU / 0.5 GiB, after about 40 minutes without
traffic, so every app was at zero):

| Step | Cold | Warm |
|---|---|---|
| First page (`GET /`, the gateway starting from zero) | 26.4 s | 0.2 s |
| Sign-in (`POST /bff/login`, gateway warm, Identity starting from zero) | 29.2 s | 2.1 s |
| `GET /warmup` (gateway and all six services from zero, in parallel) | 47 s | 0.2 s |

Both user-facing steps are well above the 10 s the product owner accepts for a first visit. One always-running gateway alone
would fix only the first page: the sign-in would still wait for Identity.

**Decision (product owner, 5 December 2026):**
- On the review and defence days the **gateway and Identity keep one replica running** (`minReplicas: 1`); the other five
  services still scale to zero and wake on their first request or queue message. The days are listed in
  `infra/always-on-windows.txt`: 10–23 December 2026 (expert reviews, the review after the freeze, the thesis), 3 January 2027
  (pre-defence) and 16 February 2027 (defence), in UTC.
- Outside those days everything scales to zero, and `warm-up.yml` wakes the apps before a demo, as before.
- **It is a parameter, not a code change:** the Bicep parameter `alwaysOn`, which `infra.yml` sets from the windows file
  (`tools/always-on.sh`) on every phase-2 deployment, and the workflow `always-on.yml`, which applies the schedule daily at
  00:05 UTC and can be run by hand with `on` or `off`. A manual switch holds until the next daily run. *(8 December 2026:
  the daily run is now the first of six scheduled runs a day that succeeds, because GitHub may drop a schedule event; a
  manual switch still holds until the next day. See [SCHEDULES.md](../operations/SCHEDULES.md).)*
- **The budget is EUR 40** (it was 35), so the 80 % alert (EUR 32) does not fire on normal usage plus a window. NFR07's EUR 35
  a month still holds for a month without a window.

**Cost of the windows** (estimate from Microsoft's published Consumption rates of USD 0.000003 per idle vCPU-second and per idle
GiB-second; the Retail Prices API lists only the free tier of these meters for North Europe): an idle 0.25 vCPU / 0.5 GiB
replica costs about USD 0.19 a day, two of them about EUR 0.36 a day before the free grant (180,000 vCPU-s and 360,000 GiB-s a
month). The December window (14 days) costs about EUR 4–5, each single day under EUR 0.50; a whole month always on would cost
about EUR 11. December's total stays near EUR 28, under the 80 % alert.

## Amendment 4 (2026-12-06): module cold starts

**Problem.** Every service scales to zero on its own, so after the sign-in each module's first page waited for its service
to start: 20–26 seconds per module, measured with `cold-start.yml` after every app had been idle (all seven at zero
replicas; signed in as a demo user, the module pages opened 10 seconds after the sign-in, in a reviewer's order). Once warm,
every page answers in 0.3–0.5 s.

| Page (first visit after sign-in) | Before | After |
|---|---|---|
| Parts | 19.6 s | 11.1 s |
| Stock (same service as Parts) | 0.4 s | 0.4 s |
| Purchase orders | 25.4 s | 26.2 s |
| Service orders | 25.8 s | 3.0 s |
| Forecasting | 26.1 s | 2.5 s |

**After** (`cold-start.yml`, all seven apps at zero again, the same order and pause): Parts, Service orders and Forecasting
improved; Purchase orders did not. Started together, the six services take about 45 seconds until all are ready (one
alone about 21 s), and Purchase orders was opened 21 seconds after the sign-in, while Procurement was still starting; the
pages opened later were ready. The banner covers the remaining waits. In the always-on windows the gateway and Identity
are already running and a service woken once stays up 45 minutes, so the wait occurs only after a pause of that length.
Waking the services on the anonymous sign-in page would gain another 20–30 seconds but would wake all six for every
visitor and every uptime probe, so it is not done. (Superseded by amendment 5: the wake-up now starts on the sign-in page, and an uptime probe never
runs the app.)

**Decision (product owner, 6 December 2026): A + B + D.**
- **A, wake on sign-in.** When a browser session becomes active (a successful sign-in, or the web app loading with a valid
  session through `GET /bff/me`), the gateway wakes every service in the background with the `/warmup` fan-out (each
  service's `/health/ready` over internal ingress). It never delays the sign-in answer and runs at most once a minute
  however many sessions start (`ServiceWakeUp`, an `IBffSessionObserver` of the BFF; the single host registers none).
- **B, a longer warm period in the always-on windows.** On the days of `infra/always-on-windows.txt` each service waits 45
  minutes after its last request before scaling to zero (`scale.cooldownPeriod` 2,700 s, Container Apps API 2025-07-01;
  the default is 300 s). The cool-down only delays the step from one replica to zero, so a service costs nothing while it is
  at zero; after real use it stays up at most 45 minutes, at the idle rate (about EUR 0.01 per service per hour). Applied
  by the same `alwaysOn` mechanism: the Bicep parameter on every phase-2 deployment and `always-on.yml` daily (a merge patch
  of the scale block, checked to change nothing else). Outside the windows the default 300 s stays.
- **D, a clear waiting state.** In the web client, a request that has waited three seconds shows "Starting the service,
  this can take up to 30 seconds." above the page (`SlowRequestHandler`, `ServiceWaitBanner`, a polite status region) until
  the answer arrives, instead of an empty table or a silent spinner. bUnit tests cover the threshold, the clearing after an
  answer or a failure, and the banner.

**Fallback, documented and not built: every service always on** (`minReplicas` 1 for all seven apps). The five further
services would cost about EUR 0.90 a day at the idle rate: about EUR 13 for the December window, about EUR 27 a month
outside it, which the EUR 40 budget does not allow all year. It stays available as a one-line change of the Bicep
condition if A + B + D prove insufficient.

## Amendment 5 (2026-12-08): the wake-up starts on the sign-in page

**Decision (product owner, 7 December 2026, before the review window of 10 December; STAGE_8_PLAN 15.43).** The gateway's
background wake-up (amendment 4, A) also starts when the sign-in page opens, not only after a sign-in. A user who opens the
sign-in page now waits for nothing extra: the six services start while they type the name and password.

**How.** The web app asks `GET /bff/me` when it loads, the sign-in page included. The BFF now tells the gateway's
`ServiceWakeUp` about every such call, the anonymous one too, so the `/warmup` fan-out runs in the background. It still runs
at most once a minute, however many browsers open the page, and never delays the answer.

**Why amendment 4's objection no longer holds.** It said a wake on the sign-in page "would wake all six for every visitor
and every uptime probe".
- An uptime probe, a crawler or a link preview fetches only the page, never runs the WebAssembly app, and so never asks
  `/bff/me`. The test `Opening_the_sign_in_page_wakes_every_service_before_the_sign_in` checks that fetching `/login` wakes
  nothing, and that the app's anonymous `/bff/me` wakes every service.
- A real visitor who opens the page costs at most one wake-up a minute. Outside the always-on windows the services return
  to zero after the default 300 s; inside them, after 45 minutes. That is at the idle rate of about EUR 0.01 per service per
  hour, within the budget of amendment 1.

**Measured.** `cold-start.yml` now does what the app does: it loads the page, asks `/bff/me`, waits while the user types
(input `typing`, default 8 s), signs in, then opens the module pages after the pause.

Measured on 8 December 2026, all seven apps at zero beforehand (run [47948656974](https://github.com/sgorgun/SmartSpare/actions/runs/47948656974); pause 10 s, typing 8 s):

| Step | Amendment 4 | Amendment 5 |
|---|---|---|
| First page (GET /), the gateway starting | — | 24.8 s |
| Sign-in, Identity starting | — | 22.9 s |
| Parts, first visit | 11.1 s | 2.6 s |
| Stock, first visit | 0.4 s | 1.1 s |
| **Purchase orders, first visit** | **26.2 s** | **2.8 s** |
| Service orders, first visit | 3.0 s | 2.4 s |
| Forecasting, first visit | 2.5 s | 2.2 s |

Every module page now opens within 3 seconds of the sign-in, Purchase orders included. What remains is the start of the
gateway and Identity themselves when everything was at zero; in the always-on windows both are already running.

## Amendment 6 (2026-12-08): one batched deploy a day in the review and defence windows

**Decision (product owner, 8 December 2026; STAGE_9_PLAN 7.2).**
1. **Effective at once:** a merge no longer waits for its production deploys. Merge on green CI, then start the next
   item; before the next merge, check that the previous commit's deploys and smoke tests are green, and fix a red one
   first. The schedule watchdog and `tools/smoke-test.sh` are the monitoring; nobody watches a deploy to the end.
2. **From 10 December 2026** (the expert reviews, then the defence windows): one batched deploy a day instead of a deploy
   per push. The owner sets `DEPLOY_ON_PUSH=false` on the morning of 10 December. Then, once a day around 20:00 Vilnius
   after main's CI is green, one command deploys every service changed since its last successful deployment:
   `gh workflow run daily-deploy.yml --ref main`.

**How.** `daily-deploy.yml` (manual only, on `main`) runs `tools/deploy_changed.py`:
- for each generated `deploy-<service>.yml`, it finds the newest run whose deploy job ran and succeeded, and diffs that
  commit with `main` against the workflow's own path filter;
- it dispatches the changed ones, each of which waits for main's green CI, migrates, deploys, smoke-tests and moves its jobs
  as on a push.

`dry_run` lists the plan; `all` deploys every service. Operation and rollback: [DEPLOYMENT.md](../operations/DEPLOYMENT.md).

3. **Every release is deployed** (owner, 8 December 2026, the same evening), independent of `DEPLOY_ON_PUSH`.
   - Publishing a stage's release (or `gh workflow run release-deploy.yml --ref main -f tag=<tag>`) deploys the tagged
     commit to every service, changed or not, so production matches the release exactly.
   - Each service is smoke-tested, the run ids go into the release notes, and the release counts as done only when the run
     is green.
   - The deployed version is visible: `GET /bff/version` and the footer show the tag.
   - A failed release deploy is fixed forward or rolled back to the previous tag (the same command with that tag); the tag
     is never moved.
   - First use: v0.9.0.

   The deploy workflows take an optional `commit` and `version`. A release deploy runs them on `main`, because the
   production environment's branch policy accepts `main` only. Each run refuses a commit that is not on `main` and waits
   for its green CI, as on a push.

**Why.** The reviewers should see an application that changes at a known time, once a day, after the day's merges and a
green CI, not with every merge. The per-service pipelines, the path filters and the smoke test stay as they are; only the
trigger changes.

**Addendum (product owner, 11 December 2026, #576): the daily deploy's own schedule.** `daily-deploy.yml` runs at 17:43 UTC
every day (off the hour) as well as by hand. Its first step is a gate: it deploys only when main's post-merge CI on the
commit is green (waiting for a run in progress) and the schedule watchdog's latest run is green, or red with an explanation
given on a manual dispatch; otherwise it skips, green, with the reasons in its summary. The watchdog checks that the daily
deploy ran. A person no longer has to start it, and a red `main` can never reach production through it.

## Amendment 7 (2026-12-27): the new pre-defence and defence windows

**Decision (product owner, 27 December 2026).** The pre-defence is on 9 January 2027 and the defence on one day between 1 and
6 February 2027, so the always-on windows of amendment 3 change:

| Window | Before | Now |
|---|---|---|
| Pre-defence | 3 January 2027 | 8–9 January 2027 |
| Defence | 16 February 2027 | 1–6 February 2027 |

What the windows do is unchanged: the gateway and Identity keep one replica, and the other five services stay up 45 minutes
after their last request. At the rate of amendment 3 (about EUR 0.36 a day) the two windows cost about EUR 3 instead of
EUR 0.72, about EUR 2.20 of it in February, within the EUR 40 budget. That rate assumes both replicas count as idle.
