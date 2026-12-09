# Cloud screenshots

Evidence for the README's [Cloud (Azure)](../../../README.md#cloud-azure) section, taken on 9 December 2026. Every screenshot
is redacted before it is committed: secret values, keys, connection strings, subscription and tenant IDs, the tenant name,
client IDs, object IDs, e-mail addresses, the owner's IP address and the Grafana Cloud stack name are blacked out. Key Vault
is shown with secret names only, never a value.

File names are `NN-<subject>.png`, numbered as below; a letter after the number (`12b`, `12c`) is another view of the same
item.

| File | Where (Azure portal unless noted) | What it shows |
|---|---|---|
| [01](01-resource-group.png) | Resource group `rg-smartspare-prod` → Overview | the deployed resources, the region North Europe, the tags |
| [02](02-container-apps.png) | Container Apps environment `cae-smartspare-prod` → Overview | the gateway and six services (and the jobs) in one environment |
| [03](03-gateway-replicas.png) | Container App `gateway` → Revisions and replicas | the active revision with one running replica |
| [04](04-gateway-ingress-https.png) | Container App `gateway` → Ingress | insecure connections off, target port 8080, the public endpoint |
| [05](05-inventory-ingress-internal.png) | Container App `inventory` → Ingress | ingress limited to the Container Apps environment (no public URL) |
| [06](06-gateway-scale.png) | Container App `gateway` → Scale | 0–3 replicas, cool-down 300 s, the HTTP rule |
| [07](07-inventory-scale.png) | Container App `inventory` → Scale | 0–1 replica, the HTTP rule and the RabbitMQ queue-length rule (`queues`) |
| [08](08-jobs.png) | Container Apps environment → the jobs | the Container Apps jobs (the schedules are in [infra/README](../../../infra/README.md#scheduled-jobs-utc)) |
| [09](09-forecast-run-executions.png) | Job `forecasting-forecast-run` → Execution history | succeeded executions, and two failed ones on 7 December |
| [10](10-postgres-networking.png) | PostgreSQL `psql-smartspare-prod` → Networking | TLS enforced, public access, "Allow Azure services", no other firewall rule |
| [11](11-postgres-require-secure-transport.png) | PostgreSQL → Server parameters, `require_secure_transport` | ON |
| [12](12-postgres-connections.png) | PostgreSQL → Metrics | active connections over 24 hours |
| [12b](12b-postgres-cpu.png) | PostgreSQL → Metrics | CPU over 24 hours |
| [12c](12c-postgres-overview.png) | PostgreSQL → Overview | Burstable B1ms, 1 vCore, 2 GiB, 32 GiB storage, PostgreSQL 17, North Europe |
| [13](13-keyvault-secrets.png) | Key Vault `kv-smartspare-prod` → Secrets | secret names only |
| [14](14-keyvault-roles.png) | Key Vault → Access control (IAM) | the apps' managed identities as Key Vault Secrets User, the owner as Secrets Officer, the pipeline's Contributor inherited from the group |
| [15](15-rg-roles-pipeline.png) | Resource group → Access control (IAM) | the pipeline's identity: Contributor and the condition-limited RBAC Administrator |
| [16](16-budget.png) | Cost Management → Budgets → `budget-smartspare-prod` | €40 a month and the evaluated spend |
| [16b](16b-budget-alerts.png) | the same budget, further down | the four alert conditions (actual 50, 80 and 100 %, forecast 100 %) |
| [17](17-cost-analysis.png) | Resource group → Cost analysis (December 2026) | actual cost to date against the budget |
| [18](18-gateway-replicas-scale.png) | Container App `gateway` → Metrics, replica count (max) | 24 hours of scaling: 0 ↔ 1, and out to 3 |
| [19](19-grafana-overview.png) | Grafana Cloud → dashboard "SmartSpare overview" | requests, 5xx rate and p95 latency per service and route |
| [19b](19b-grafana-messaging.png) | Grafana Cloud → dashboard "SmartSpare messaging" | queued messages and dead letters per queue, published messages (the broker metrics job) |
| [20](20-grafana-trace.png) | Grafana Cloud → Explore (Tempo) | one request's trace: the gateway, the Forecasting service and its PostgreSQL query |
| [21](21-grafana-alert-rules.png), [21b](21b-grafana-alert-rules.png), [21c](21c-grafana-alert-rules.png) | Grafana Cloud → Alerting → Alert rules | the 11 provisioned rules, all normal |
| [22](22-deploy-gateway-run.png) | GitHub → Actions → a `deploy-gateway.yml` run | waiting for CI, image, revision, smoke test and the jobs moved, all green |
| [23](23-fault-tolerance-results.png) | GitHub → Actions → `fault-tolerance.yml`, summary | the four scenarios passed |
| [23b](23b-fault-tolerance-run.png) | the same run | the run on `main` and its duration |
| [24](24-start-page.png) | The public URL in a browser | the signed-in start page |
| [24b](24b-start-page-version.png) | the same page, scrolled | the version footer (the deployed commit) |
| [24c](24c-sign-in.png) | The public URL, signed out | the sign-in page |
