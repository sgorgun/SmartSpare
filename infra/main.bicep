// SmartSpare in Azure (ADR 0009 amended, ADR 0015–0020, STAGE_4_PLAN 8.5–8.8, STAGE_8_PLAN 15.29–15.30): inside the resource
// group rg-smartspare-prod, which the owner creates; the pipeline's identity holds Contributor on that group only (least
// privilege, ADR 0009 amendment 2). The Container Apps environment, the gateway and six services, the jobs, PostgreSQL 17,
// ACR, Key Vault and the gateway's key-ring storage. CloudAMQP and Grafana Cloud are created by hand; every secret goes to
// Key Vault (tools/azure-secrets.sh, run by the owner).
//
// Two phases (deployApps): `false` creates the platform and the budget, so the registry and Key Vault exist before any
// image or secret; `true` adds the apps and jobs once the images are pushed and the secrets are set.
targetScope = 'resourceGroup'

@description('Short environment name, part of every resource name.')
@allowed(['prod', 'dev'])
param environmentName string = 'prod'

@description('Azure region (ADR 0022: North Europe); the owner creates the resource group there. ACR in the same region keeps image pulls short.')
param location string = 'northeurope'

@description('Image tag of every app and job: the commit SHA from the pipeline.')
param imageTag string

@description('The version GET /bff/version reports (SMARTSPARE_VERSION): the release tag at the commit, otherwise the image tag; the same value the deploy workflows set, so an infrastructure deploy keeps it (STAGE_10_PLAN R11).')
param appVersion string = imageTag

@description('Server admin of PostgreSQL; used only by the migrations job to bootstrap the logins (ADR 0020), never by an app.')
param postgresAdminLogin string = 'smartspareadmin'

@secure()
@description('Server admin password, passed from a GitHub secret; the same value is in Key Vault for the bootstrap (db-admin).')
param postgresAdminPassword string

@description('Addresses that get the budget alerts (NFR07: at most EUR 35 a month).')
param budgetContactEmails array

@description('Monthly budget in the subscription currency (ADR 0009 amendment 3: EUR 40, so the always-on windows do not set off the 80 % alert).')
param monthlyBudget int = 40

@description('First day of the budget period (yyyy-MM-01); the month of the first deployment, so the alerts cover it.')
param budgetStartDate string = '2026-12-01'

@description('Deploy the apps and jobs (phase 2); false deploys the platform and the budget only (phase 1).')
param deployApps bool = true

@description('Deploy the broker metrics cron job (STAGE_4_PLAN 6.2).')
param deployBrokerMetricsJob bool = false

@description('Keep one replica of the gateway and Identity running (ADR 0009 amendment 3); the workflow sets it from infra/always-on-windows.txt.')
param alwaysOn bool = false

var name = 'smartspare-${environmentName}'

module platform 'modules/platform.bicep' = {
  params: {
    name: name
    location: location
    postgresAdminLogin: postgresAdminLogin
    postgresAdminPassword: postgresAdminPassword
  }
}

module apps 'modules/apps.bicep' = if (deployApps) {
  params: {
    location: location
    imageTag: imageTag
    appVersion: appVersion
    environmentId: platform.outputs.environmentId
    registryServer: platform.outputs.registryServer
    keyVaultUri: platform.outputs.keyVaultUri
    identityList: platform.outputs.identities
    dataProtectionBlobUri: platform.outputs.dataProtectionBlobUri
    dataProtectionKeyId: platform.outputs.dataProtectionKeyId
    deployBrokerMetricsJob: deployBrokerMetricsJob
    alwaysOn: alwaysOn
  }
}

module budget 'modules/budget.bicep' = {
  params: {
    name: name
    amount: monthlyBudget
    startDate: budgetStartDate
    contactEmails: budgetContactEmails
  }
}

output registryServer string = platform.outputs.registryServer
output registryName string = platform.outputs.registryName
output keyVaultName string = platform.outputs.keyVaultName
output postgresHost string = platform.outputs.postgresHost
output gatewayUrl string = deployApps ? apps!.outputs.gatewayUrl : ''
