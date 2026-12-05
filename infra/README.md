# Infrastructure

Azure resources of SmartSpare in Bicep (ADR 0009 and its amendments, ADRs 0015–0020, STAGE_4_PLAN 8.5–8.8). The templates
deploy into the resource group `rg-smartspare-prod`, which the owner creates; the pipeline's identity holds Contributor on
that group only (ADR 0009 amendment 2).

| File | Contents |
|---|---|
| `main.bicep` | Resource-group scope: the platform, the apps and jobs (phase 2, `deployApps`) and the budget |
| `modules/platform.bicep` | One managed identity per app and job; ACR Basic; Key Vault (RBAC) with the gateway's Data Protection key; storage for the gateway's key ring; PostgreSQL 17 B1ms (TLS required, four allow-listed extensions); the Container Apps environment (Consumption, no Log Analytics) |
| `modules/apps.bicep` | The gateway (external ingress, 0–3 replicas on HTTP concurrency) and six services (internal ingress, 0–1 replicas), 0.25 vCPU / 0.5 GiB; the KEDA queue rule for consumers; the `migrations` job; the production cron jobs; the manual `demo-refresh` job; the `broker-metrics` job (off) |
| `modules/budget.bicep` | The €35 monthly budget with alerts at 50, 80 and 100 % and at a 100 % forecast |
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
| `db-migrator` | connection string of `smartspare_migrator` | the `migrations` and `demo-refresh` jobs |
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
| `demo-refresh` | migrations, `refresh-demo-data --parts 2000 --confirm` | manual only |
| `migrations` | migrations, `migrate [--module <name>]` | manual, by the deploy workflows |

`run-job.yml` starts any of them by hand and waits for the result.

## First deployment, from zero

Steps marked **owner** run in the owner's terminal (`az`, `gh`) or the portal; the others are workflow runs. Placeholders in
`<angle brackets>`; never paste a secret into a chat or an issue.

In Git Bash on Windows, run `export MSYS_NO_PATHCONV=1` first: Git Bash converts arguments that start with `/` (the resource
IDs passed to `--scope`) into Windows paths.

1. **Owner: subscription, providers, resource group.**

   ```bash
   az login
   az account set --subscription <subscription-id>
   for p in Microsoft.App Microsoft.ContainerRegistry Microsoft.DBforPostgreSQL Microsoft.KeyVault Microsoft.Storage \
            Microsoft.ManagedIdentity Microsoft.Consumption Microsoft.OperationalInsights; do
     az provider register --namespace "$p" --wait
   done
   az group create --name rg-smartspare-prod --location northeurope --tags application=smartspare environment=prod
   ```

2. **Owner: the pipeline's identity (OIDC, no secret), least privilege on the resource group.**

   ```bash
   APP_ID=$(az ad app create --display-name smartspare-github-deploy --query appId --output tsv)
   az ad sp create --id "$APP_ID"
   cat > federated.json <<'JSON'
   {"name": "github-production", "issuer": "https://token.actions.githubusercontent.com",
    "subject": "repo:sgorgun/SmartSpare:environment:production", "audiences": ["api://AzureADTokenExchange"]}
   JSON
   az ad app federated-credential create --id "$APP_ID" --parameters federated.json
   rm federated.json
   SP=$(az ad sp show --id "$APP_ID" --query id --output tsv)
   RG=$(az group show --name rg-smartspare-prod --query id --output tsv)
   az role assignment create --assignee-object-id "$SP" --assignee-principal-type ServicePrincipal \
     --role Contributor --scope "$RG"
   # The four roles the templates assign (AcrPull, Key Vault Secrets User, Key Vault Crypto Service Encryption User,
   # Storage Blob Data Contributor), to service principals only.
   ROLES='7f951dda-4ed3-4680-a7ca-43fe172d538d, 4633458b-17de-408a-b874-0445c86b69e6, e147488a-f6f5-4113-8e2d-b22465e65bf6, ba92f5b4-2d11-453d-a403-e96b0029c9fe'
   CONDITION="((!(ActionMatches{'Microsoft.Authorization/roleAssignments/write'})) OR (@Request[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES} AND @Request[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'})) AND ((!(ActionMatches{'Microsoft.Authorization/roleAssignments/delete'})) OR (@Resource[Microsoft.Authorization/roleAssignments:RoleDefinitionId] ForAnyOfAnyValues:GuidEquals {$ROLES} AND @Resource[Microsoft.Authorization/roleAssignments:PrincipalType] ForAnyOfAnyValues:StringEqualsIgnoreCase {'ServicePrincipal'}))"
   az role assignment create --assignee-object-id "$SP" --assignee-principal-type ServicePrincipal \
     --role "Role Based Access Control Administrator" --scope "$RG" \
     --condition-version 2.0 --condition "$CONDITION"
   ```

3. **Owner: GitHub.** The environment `production`, the sign-in variables, the budget address and the admin password (typed at
   the prompt; keep it, `tools/azure-secrets.sh` asks for it again).

   ```bash
   gh api --method PUT repos/sgorgun/SmartSpare/environments/production
   gh variable set AZURE_CLIENT_ID --body "$APP_ID"
   gh variable set AZURE_TENANT_ID --body "$(az account show --query tenantId --output tsv)"
   gh variable set AZURE_SUBSCRIPTION_ID --body "<subscription-id>"
   gh variable set RESOURCE_GROUP --body rg-smartspare-prod
   gh variable set BUDGET_EMAIL --body "<budget e-mail address>"
   gh secret set POSTGRES_ADMIN_PASSWORD   # 8-128 characters, letters, digits and symbols
   ```

4. **Phase 1, the platform:** `gh workflow run infra.yml -f mode=deploy -f phase=platform`. Then set `ACR_NAME`
   (`acrsmartspareprod`) and `ACR_LOGIN_SERVER` (`acrsmartspareprod.azurecr.io`).

5. **Owner: the secrets.**

   ```bash
   VAULT=$(az keyvault show --name kv-smartspare-prod --query id --output tsv)
   az role assignment create --assignee "$(az ad signed-in-user show --query id --output tsv)" \
     --assignee-principal-type User --role "Key Vault Secrets Officer" --scope "$VAULT"
   tools/azure-secrets.sh rg-smartspare-prod
   ```

6. **The images:** `gh workflow run images.yml` (every image at the commit).
7. **Phase 2, the apps and jobs:** `gh workflow run infra.yml -f mode=deploy -f phase=apps` (same commit as step 6). Set
   `GATEWAY_URL` from the deployment's output.
8. **The database:** `gh workflow run deploy-migrations.yml` (the first run bootstraps the logins and migrates every module).
9. **The services:** each `deploy-<service>.yml` (build, migrate the module, roll out, smoke test through `/warmup`).
10. **Demo data and the first forecast:** `run-job.yml` with `demo-refresh`, then `forecasting-train`, then
    `forecasting-forecast-run`.
11. **Check:** the gateway URL answers, sign-in works, every module's page opens, a forecast run succeeds, and every cron job
    has a successful execution.

`DEPLOY_ON_PUSH=true` then deploys every push to `main`; `DB_SCHEDULE_ENABLED` stays off (the database must stay reachable).

## Cost control and teardown

The €35 budget alerts the owner at 50, 80 and 100 % and at a 100 % forecast. To remove every paid resource after the review:

```bash
az group delete --name rg-smartspare-prod --yes
```

Key Vault has purge protection: the deleted vault stays soft-deleted for 7 days at no charge and is then removed; its name
cannot be reused until then.

Validate the templates locally with `az bicep build --file infra/main.bicep` and `az bicep lint --file infra/main.bicep`.
