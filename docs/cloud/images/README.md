# Cloud screenshots

Evidence for the README's [Cloud (Azure)](../../../README.md#cloud-azure) section. Every screenshot is redacted before it is
committed: secret values, keys, connection strings, subscription and tenant IDs, client IDs, object IDs and e-mail addresses
are blacked out. Key Vault is shown with secret names only, never a value.

File names are `NN-<subject>.png`, numbered as below.

| # | Where (Azure portal unless noted) | What it shows |
|---|---|---|
| 01 | Resource group `rg-smartspare-prod` → Overview | every deployed resource, the region |
| 02 | Container Apps environment `cae-smartspare-prod` → Apps | the gateway and six services in one environment |
| 03 | Container App `gateway` → Revisions and replicas | the active revision, its replica count and health |
| 04 | Container App `gateway` → Ingress | external ingress, HTTPS only (insecure connections off) |
| 05 | Container App `inventory` → Ingress | internal ingress (no public URL) |
| 06 | Container App `gateway` → Scale | 0–3 replicas, the HTTP rule (and minimum 1 on an always-on day) |
| 07 | Container App `inventory` → Scale | the HTTP rule and the RabbitMQ queue-length rule |
| 08 | Container Apps jobs (environment → Jobs) | the cron jobs with their schedules |
| 09 | Job `forecasting-forecast-run` → Execution history | a succeeded execution |
| 10 | PostgreSQL `psql-smartspare-prod` → Networking | public access, the "Allow Azure services" rule, no other rule |
| 11 | PostgreSQL → Server parameters, `require_secure_transport` | ON |
| 12 | PostgreSQL → Monitoring (Metrics) | CPU, memory and active connections |
| 13 | Key Vault `kv-smartspare-prod` → Secrets | secret names only |
| 14 | Key Vault → Access control (IAM) → Role assignments | the apps' identities as Key Vault Secrets User, the owner as Secrets Officer |
| 15 | Resource group → Access control (IAM) → Role assignments | the pipeline's identity: Contributor and the condition-limited RBAC Administrator |
| 16 | Cost Management → Budgets → `budget-smartspare-prod` | €40, the four alert conditions |
| 17 | Cost Management → Cost analysis (resource group, this month) | actual cost by resource |
| 18 | Container App `gateway` → Metrics | replica count and requests during the load test (scale-out) |
| 19 | Grafana Cloud → the per-service dashboard | rate, errors and duration of the deployed services |
| 20 | Grafana Cloud → Explore (Tempo) | one request's trace across the gateway, a service and the database |
| 21 | Grafana Cloud → Alerting → Alert rules | the provisioned rules and the uptime check |
| 22 | GitHub → Actions → a `deploy-<service>.yml` run | gates, image, migration, revision, smoke test all green |
| 23 | GitHub → Actions → the fault-tolerance workflow run | the four scenarios passed |
| 24 | The public URL in a browser | the signed-in start page |
