// The gateway, the six module services and the jobs (ADR 0015, ADR 0020, STAGE_4_PLAN 8.5): 0.25 vCPU / 0.5 GiB each,
// scale to zero, at most one replica, single revision mode. Secrets are Key Vault references resolved with each app's
// own identity; the values are put into Key Vault by hand (stage 10, #85).
//
// Key Vault secrets:
//   db-<service>, db-migrator         connection strings (one login per service, ADR 0015 §5)
//   messaging, rabbitmq-management    CloudAMQP's AMQPS URL and management URL (ADR 0017, KEDA http mode)
//   internal-token-signing-key        PEM of the gateway's ES256 key; internal-token-jwks its public JWKS (ADR 0016)
//   otlp-endpoint, otlp-headers       Grafana Cloud's OTLP gateway and its Authorization header (ADR 0018)
//   db-admin, pwd-<login>             the server admin's connection and every login's password, read only by the migrations
//                                     job to bootstrap the logins (ADR 0020); no app reads them
//   demo-user-password, superadmin-password   the demo users' passwords, read only by the demo-refresh job (ADR 0032)
//
// Every secret is written by the owner with tools/azure-secrets.sh; nothing here or in the pipeline holds a value.

param location string
param imageTag string
param appVersion string
param environmentId string
param registryServer string
param keyVaultUri string
@description('The identities of platform.bicep, one per app and job: { name, id, clientId }.')
param identityList array
param dataProtectionBlobUri string
param dataProtectionKeyId string
param deployBrokerMetricsJob bool
@description('One replica of the gateway and Identity always runs: no cold start on the first page or at sign-in (ADR 0009 amendment 3).')
param alwaysOn bool

var identities = toObject(identityList, entry => entry.name)

// Services whose consumers wake on their queues (KEDA rabbitmq scaler in http mode, STAGE_4_PLAN 5.6). Fleet and Forecasting
// since F29 (STAGE_8_PLAN 12.1): a job process runs no consumers, so the forecast run's planning snapshot (Fleet's answer,
// and Forecasting applying both answers) and the training's demand copy waited for apps that nothing woke.
var consumers = ['inventory', 'fleet', 'forecasting']
var services = ['identity', 'inventory', 'fleet', 'procurement', 'forecasting', 'reporting']

var resources = {
  cpu: json('0.25')
  memory: '0.5Gi'
}

// The logins the bootstrap creates (MigrationRunner BootstrapPasswords; db/bootstrap/000_bootstrap_cluster.sql).
var logins = ['Migrator', 'Api', 'Jobs', 'Reporting', 'Identity', 'Inventory', 'Fleet', 'Procurement', 'Forecasting']
var passwordSecrets = [for login in logins: secret(keyVaultUri, 'pwd-${toLower(login)}', identities.migrations.id)]
var passwordEnv = [for login in logins: { name: 'Migrations__Passwords__${login}', secretRef: 'pwd-${toLower(login)}' }]

// The production cron jobs (#85; never cut): each runs `--job <name>` in its owning service's image with that service's
// identity, login and secrets (ADR 0024: jobs act as the system user). Schedules in UTC.
var scheduledJobs = [
  { name: 'inventory-reservation-expiry', service: 'inventory', job: 'inventory.reservation-expiry', cron: '*/15 * * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'inventory-demand-publish', service: 'inventory', job: 'inventory.demand-publish', cron: '5-59/15 * * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'outbox-retention-identity', service: 'identity', job: 'outbox-retention', cron: '30 3 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'outbox-retention-inventory', service: 'inventory', job: 'outbox-retention', cron: '31 3 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'outbox-retention-fleet', service: 'fleet', job: 'outbox-retention', cron: '32 3 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'outbox-retention-procurement', service: 'procurement', job: 'outbox-retention', cron: '33 3 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'outbox-retention-forecasting', service: 'forecasting', job: 'outbox-retention', cron: '34 3 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'reporting-audit-purge', service: 'reporting', job: 'reporting.audit-purge', cron: '0 4 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  { name: 'procurement-lead-time-publish', service: 'procurement', job: 'procurement.lead-time-publish', cron: '45 2 * * *', cpu: '0.25', memory: '0.5Gi', timeout: 600 }
  // The weekly training: the full backtest on 2,000 SKUs takes minutes on several cores (#85: at least 45 minutes' timeout).
  { name: 'forecasting-train', service: 'forecasting', job: 'forecasting.train', cron: '0 3 * * 0', cpu: '2.0', memory: '4Gi', timeout: 7200 }
  { name: 'forecasting-forecast-run', service: 'forecasting', job: 'forecasting.forecast-run', cron: '0 5 * * 1', cpu: '1.0', memory: '2Gi', timeout: 1800 }
]

func secret(vaultUri string, name string, identityId string) object => {
  name: name
  keyVaultUrl: '${vaultUri}secrets/${name}'
  identity: identityId
}

func telemetry(app string, tag string) array => [
  { name: 'OTEL_SERVICE_NAME', value: app }
  { name: 'OTEL_RESOURCE_ATTRIBUTES', value: 'deployment.environment.name=prod,service.version=${tag}' }
  { name: 'OTEL_EXPORTER_OTLP_PROTOCOL', value: 'http/protobuf' }
  { name: 'OTEL_EXPORTER_OTLP_ENDPOINT', secretRef: 'otlp-endpoint' }
  { name: 'OTEL_EXPORTER_OTLP_HEADERS', secretRef: 'otlp-headers' }
]

// What GET /bff/version reports (ADR 0009 amendment 6). The deploy workflows set the same two variables on each new revision
// (DEPLOY_VERSION, DEPLOY_SHA); setting them here too means an infrastructure deploy keeps them (STAGE_10_PLAN R11).
var versionEnv = [
  { name: 'SMARTSPARE_VERSION', value: appVersion }
  { name: 'SMARTSPARE_COMMIT', value: imageTag }
]

// Probes on the ServiceDefaults endpoints; the start-up probe tolerates a cold start (STAGE_4_PLAN 8.7).
var probes = [
  {
    type: 'Startup'
    httpGet: { path: '/health/live', port: 8080 }
    periodSeconds: 2
    failureThreshold: 30
  }
  {
    type: 'Liveness'
    httpGet: { path: '/health/live', port: 8080 }
    periodSeconds: 30
  }
  {
    type: 'Readiness'
    httpGet: { path: '/health/ready', port: 8080 }
    periodSeconds: 10
  }
]

resource gateway 'Microsoft.App/containerApps@2024-03-01' = {
  name: 'gateway'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.gateway.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      ingress: {
        external: true
        targetPort: 8080
        transport: 'auto'
        allowInsecure: false
      }
      registries: [{ server: registryServer, identity: identities.gateway.id }]
      secrets: [
        secret(keyVaultUri, 'internal-token-signing-key', identities.gateway.id)
        secret(keyVaultUri, 'otlp-endpoint', identities.gateway.id)
        secret(keyVaultUri, 'otlp-headers', identities.gateway.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'gateway'
          image: '${registryServer}/smartspare/gateway:${imageTag}'
          resources: resources
          probes: probes
          env: concat(telemetry('gateway', imageTag), [
            { name: 'AZURE_CLIENT_ID', value: identities.gateway.clientId }
            { name: 'InternalTokens__SigningKey', secretRef: 'internal-token-signing-key' }
            { name: 'DataProtection__BlobUri', value: dataProtectionBlobUri }
            { name: 'DataProtection__KeyVaultKeyId', value: dataProtectionKeyId }
            // Only the ingress reaches the gateway; trust its rightmost X-Forwarded-For (STAGE_4_PLAN 2.5, #48).
            { name: 'ForwardedHeaders__TrustContainerAppsIngress', value: 'true' }
            // How soon a rights change or a leaving employee reaches an open session (ADR 0026 decision 4, STAGE_7_PLAN 1.4);
            // the code's default too, stated here so the window is visible in the deployment. Stage 7 adds no consumer setting.
            { name: 'Bff__Session__CheckInterval', value: '00:00:30' }
          ], versionEnv)
        }
      ]
      // The gateway scales out on HTTP load (ADR 0009 amendment 2, item 6): it holds no database connection and its key ring
      // is shared in Blob Storage, so any replica serves any cookie. The services stay at 0-1 (B1ms's 35 connections).
      scale: {
        minReplicas: alwaysOn ? 1 : 0
        maxReplicas: 3
        rules: [
          {
            name: 'http'
            http: { metadata: { concurrentRequests: '10' } }
          }
        ]
      }
    }
  }
}

// 2025-07-01 (GA) for scale.cooldownPeriod (ADR 0009 amendment 4); the jobs keep 2024-03-01.
resource service 'Microsoft.App/containerApps@2025-07-01' = [for name in services: {
  name: name
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities[name].id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      activeRevisionsMode: 'Single'
      // Internal only: reachable from the gateway (and other services) by app name, never from the internet.
      ingress: {
        external: false
        targetPort: 8080
        transport: 'auto'
      }
      registries: [{ server: registryServer, identity: identities[name].id }]
      secrets: concat([
        secret(keyVaultUri, 'db-${name}', identities[name].id)
        secret(keyVaultUri, 'messaging', identities[name].id)
        secret(keyVaultUri, 'internal-token-jwks', identities[name].id)
        secret(keyVaultUri, 'otlp-endpoint', identities[name].id)
        secret(keyVaultUri, 'otlp-headers', identities[name].id)
      ], contains(consumers, name) ? [secret(keyVaultUri, 'rabbitmq-management', identities[name].id)] : [])
    }
    template: {
      containers: [
        {
          name: name
          image: '${registryServer}/smartspare/${name}:${imageTag}'
          resources: resources
          probes: probes
          env: concat(telemetry(name, imageTag), [
            { name: 'AZURE_CLIENT_ID', value: identities[name].clientId }
            { name: 'ConnectionStrings__smartspare', secretRef: 'db-${name}' }
            { name: 'ConnectionStrings__messaging', secretRef: 'messaging' }
            { name: 'InternalTokens__Jwks', secretRef: 'internal-token-jwks' }
          ], versionEnv)
        }
      ]
      scale: {
        // Identity answers the sign-in; it stays up with the gateway in the always-on windows.
        minReplicas: alwaysOn && name == 'identity' ? 1 : 0
        maxReplicas: 1
        // In the always-on windows a service woken by a session stays up 45 minutes after its last request instead of 5
        // (ADR 0009 amendment 4); the cool-down only delays the step from one replica to zero.
        cooldownPeriod: alwaysOn ? 2700 : 300
        rules: concat([
          {
            name: 'http'
            http: { metadata: { concurrentRequests: '20' } }
          }
        ], contains(consumers, name) ? [
          {
            // Wakes the consumer when one of its queues has messages, through the management API: no AMQP connection
            // per poll (STAGE_4_PLAN 5.6, verified on the free plan in BROKER.md; checked behind Container Apps in #85).
            name: 'queues'
            custom: {
              type: 'rabbitmq'
              metadata: {
                protocol: 'http'
                mode: 'QueueLength'
                value: '1'
                activationValue: '0'
                useRegex: 'true'
                // Event queues only (<module>.<Event>.v<N>): a message parked in <module>.dead-letter must not keep the app up.
                queueName: '^${name}\\..*\\.v[0-9]+$'
              }
              auth: [{ secretRef: 'rabbitmq-management', triggerParameter: 'host' }]
            }
          }
        ] : [])
      }
    }
  }
}]

// ADR 0020: one manual job; each pipeline starts it with its commit's image and `migrate --module <name>`
// (tools/run-migration-job.sh). It connects as smartspare_migrator.
resource migrations 'Microsoft.App/jobs@2024-03-01' = {
  name: 'migrations'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.migrations.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 1800
      replicaRetryLimit: 0
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
      registries: [{ server: registryServer, identity: identities.migrations.id }]
      secrets: concat([
        secret(keyVaultUri, 'db-migrator', identities.migrations.id)
        secret(keyVaultUri, 'db-admin', identities.migrations.id)
        secret(keyVaultUri, 'otlp-endpoint', identities.migrations.id)
        secret(keyVaultUri, 'otlp-headers', identities.migrations.id)
      ], passwordSecrets)
    }
    template: {
      containers: [
        {
          name: 'migrations'
          image: '${registryServer}/smartspare/migrations:${imageTag}'
          args: ['migrate']
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          // The admin connection only lets the first run create the database and the logins; it skips once they exist.
          env: concat(telemetry('migrations', imageTag), [
            { name: 'Migrations__ConnectionString', secretRef: 'db-migrator' }
            { name: 'Migrations__AdminConnectionString', secretRef: 'db-admin' }
          ], passwordEnv)
        }
      ]
    }
  }
}

resource scheduled 'Microsoft.App/jobs@2024-03-01' = [for job in scheduledJobs: {
  name: job.name
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities[job.service].id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      replicaTimeout: job.timeout
      replicaRetryLimit: 0
      scheduleTriggerConfig: {
        cronExpression: job.cron
        parallelism: 1
        replicaCompletionCount: 1
      }
      registries: [{ server: registryServer, identity: identities[job.service].id }]
      secrets: [
        secret(keyVaultUri, 'db-${job.service}', identities[job.service].id)
        secret(keyVaultUri, 'messaging', identities[job.service].id)
        secret(keyVaultUri, 'internal-token-jwks', identities[job.service].id)
        secret(keyVaultUri, 'otlp-endpoint', identities[job.service].id)
        secret(keyVaultUri, 'otlp-headers', identities[job.service].id)
      ]
    }
    template: {
      containers: [
        {
          name: job.name
          image: '${registryServer}/smartspare/${job.service}:${imageTag}'
          args: ['--job', job.job]
          resources: {
            cpu: json(job.cpu)
            memory: job.memory
          }
          env: concat(telemetry(job.name, imageTag), [
            { name: 'AZURE_CLIENT_ID', value: identities[job.service].clientId }
            { name: 'ConnectionStrings__smartspare', secretRef: 'db-${job.service}' }
            { name: 'ConnectionStrings__messaging', secretRef: 'messaging' }
            { name: 'InternalTokens__Jwks', secretRef: 'internal-token-jwks' }
          ])
        }
      ]
    }
  }
}]

// ADR 0032 (#85): the demo refresh, started by hand only (`az containerapp job start --name demo-refresh`). The demo flag is set on
// this job alone; without it the runner refuses. It connects as smartspare_migrator and purges the broker's queues.
resource demoRefresh 'Microsoft.App/jobs@2024-03-01' = {
  name: 'demo-refresh'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.migrations.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 3600
      replicaRetryLimit: 0
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
      registries: [{ server: registryServer, identity: identities.migrations.id }]
      secrets: [
        secret(keyVaultUri, 'db-migrator', identities.migrations.id)
        secret(keyVaultUri, 'messaging', identities.migrations.id)
        secret(keyVaultUri, 'demo-user-password', identities.migrations.id)
        secret(keyVaultUri, 'superadmin-password', identities.migrations.id)
        secret(keyVaultUri, 'otlp-endpoint', identities.migrations.id)
        secret(keyVaultUri, 'otlp-headers', identities.migrations.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'demo-refresh'
          image: '${registryServer}/smartspare/migrations:${imageTag}'
          args: ['refresh-demo-data', '--parts', '2000', '--confirm']
          resources: {
            cpu: json('1.0')
            memory: '2Gi'
          }
          env: concat(telemetry('demo-refresh', imageTag), [
            { name: 'Migrations__ConnectionString', secretRef: 'db-migrator' }
            { name: 'ConnectionStrings__messaging', secretRef: 'messaging' }
            { name: 'SMARTSPARE_DEMO_ENVIRONMENT', value: 'true' }
            { name: 'SMARTSPARE_DEMO_USER_PASSWORD', secretRef: 'demo-user-password' }
            { name: 'SMARTSPARE_SUPERADMIN_PASSWORD', secretRef: 'superadmin-password' }
          ])
        }
      ]
    }
  }
}

// #454 (STAGE_8_PLAN 15.37 item 7, 15.39): the demo decisions, started by hand only, after the refresh and the forecasting
// pipeline (inventory-demand-publish, forecasting-train, forecasting-forecast-run): the demo users decide the latest run's
// proposals (db/testdata/T002__demo_decisions.sql). Like the refresh, the demo flag is set on this job alone and it connects
// as smartspare_migrator; it needs neither the broker nor any password.
resource demoDecisions 'Microsoft.App/jobs@2024-03-01' = {
  name: 'demo-decisions'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.migrations.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Manual'
      replicaTimeout: 1800
      replicaRetryLimit: 0
      manualTriggerConfig: {
        parallelism: 1
        replicaCompletionCount: 1
      }
      registries: [{ server: registryServer, identity: identities.migrations.id }]
      secrets: [
        secret(keyVaultUri, 'db-migrator', identities.migrations.id)
        secret(keyVaultUri, 'otlp-endpoint', identities.migrations.id)
        secret(keyVaultUri, 'otlp-headers', identities.migrations.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'demo-decisions'
          image: '${registryServer}/smartspare/migrations:${imageTag}'
          args: ['demo-decisions', '--confirm']
          resources: {
            cpu: json('0.5')
            memory: '1Gi'
          }
          env: concat(telemetry('demo-decisions', imageTag), [
            { name: 'Migrations__ConnectionString', secretRef: 'db-migrator' }
            { name: 'SMARTSPARE_DEMO_ENVIRONMENT', value: 'true' }
          ])
        }
      ]
    }
  }
}

// STAGE_4_PLAN 6.2: every 15 minutes (UTC), in the Reporting image; the job itself comes with 4j and its schedule with #85.
resource brokerMetrics 'Microsoft.App/jobs@2024-03-01' = if (deployBrokerMetricsJob) {
  name: 'broker-metrics'
  location: location
  identity: {
    type: 'UserAssigned'
    userAssignedIdentities: { '${identities.reporting.id}': {} }
  }
  properties: {
    environmentId: environmentId
    workloadProfileName: 'Consumption'
    configuration: {
      triggerType: 'Schedule'
      replicaTimeout: 300
      replicaRetryLimit: 0
      scheduleTriggerConfig: {
        cronExpression: '*/15 * * * *'
        parallelism: 1
        replicaCompletionCount: 1
      }
      registries: [{ server: registryServer, identity: identities.reporting.id }]
      secrets: [
        secret(keyVaultUri, 'db-reporting', identities.reporting.id)
        secret(keyVaultUri, 'messaging', identities.reporting.id)
        secret(keyVaultUri, 'rabbitmq-management', identities.reporting.id)
        secret(keyVaultUri, 'internal-token-jwks', identities.reporting.id)
        secret(keyVaultUri, 'otlp-endpoint', identities.reporting.id)
        secret(keyVaultUri, 'otlp-headers', identities.reporting.id)
      ]
    }
    template: {
      containers: [
        {
          name: 'broker-metrics'
          image: '${registryServer}/smartspare/reporting:${imageTag}'
          args: ['--job', 'reporting.broker-metrics']
          resources: resources
          env: concat(telemetry('broker-metrics', imageTag), [
            { name: 'ConnectionStrings__smartspare', secretRef: 'db-reporting' }
            { name: 'ConnectionStrings__messaging', secretRef: 'messaging' }
            { name: 'RabbitMq__ManagementUrl', secretRef: 'rabbitmq-management' }
            { name: 'InternalTokens__Jwks', secretRef: 'internal-token-jwks' }
          ])
        }
      ]
    }
  }
}

output gatewayUrl string = 'https://${gateway.properties.configuration.ingress.fqdn}'
