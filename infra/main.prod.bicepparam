// Parameters of the production environment (ADR 0009). The image tag, the PostgreSQL admin password and the budget's
// e-mail address come from the workflow (commit SHA, GitHub secret, repository variable), never from this file. The phase
// (DEPLOY_APPS) is the workflow's input: false for the platform and the budget, true for the apps and jobs as well.
// ALWAYS_ON comes from tools/always-on.sh (the windows in infra/always-on-windows.txt, ADR 0009 amendment 3).
using 'main.bicep'

param environmentName = 'prod'
param imageTag = readEnvironmentVariable('IMAGE_TAG', 'bootstrap')
param appVersion = readEnvironmentVariable('APP_VERSION', readEnvironmentVariable('IMAGE_TAG', 'bootstrap'))
param postgresAdminPassword = readEnvironmentVariable('POSTGRES_ADMIN_PASSWORD', '')
param budgetContactEmails = [readEnvironmentVariable('BUDGET_EMAIL', '')]
param monthlyBudget = 40
param budgetStartDate = '2026-12-01'
param deployApps = bool(readEnvironmentVariable('DEPLOY_APPS', 'true'))
// The broker metrics job (every 15 minutes, 0.25 vCPU, within the free grant) feeds the "Dead letters" and "Queued
// messages" alerts (STAGE_10_PLAN R9, owner step O7).
param deployBrokerMetricsJob = true
param alwaysOn = bool(readEnvironmentVariable('ALWAYS_ON', 'false'))
