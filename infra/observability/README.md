# Observability as code

Dashboards, alert rules and the local stack's configuration (ADR 0018, STAGE_4_PLAN 6.3–6.4). The AppHost mounts this
folder with `--topology services`. The same dashboards and rules are provisioned to Grafana Cloud by
[`infra/grafana`](../grafana) (Terraform, PR 4j).

| Path | What |
|---|---|
| `collector/config.yaml` | OpenTelemetry Collector: OTLP in; metrics to Prometheus, logs to Loki, traces to Tempo, everything to the Aspire dashboard |
| `collector/grafana-cloud.yaml` | Added by the AppHost when it has the `GrafanaCloud:*` user secrets: everything also to the Grafana Cloud stack ([infra/grafana](../grafana/README.md#2-send-the-local-services-topologys-telemetry-to-the-stack)) |
| `prometheus/prometheus.yml` | OTLP receiver, the promoted resource attributes, Tempo's span metrics by remote write |
| `loki/config.yaml`, `tempo/tempo.yaml` | Single-binary Loki and Tempo on local storage |
| `grafana/provisioning/` | Data sources (local only; `usage` is an alias of the local Prometheus for Grafana Cloud's usage data source), the dashboard provider, and the alert rules (`alerting/rules.json`) |
| `dashboards/` | The dashboards, by uid |

**Dashboards**
- `aspnetcore` and `aspnetcore-endpoint`: the .NET team's ASP.NET Core dashboards, grafana.com IDs 19924 and 19925, which [Microsoft's metrics docs](https://learn.microsoft.com/aspnet/core/metrics/overview) link to. They are stored with the data source fixed to the uid `prometheus`.
- `smartspare-overview`: requests, 5xx rate and p95 per service and route, and a "Business (stage 7)" row (7v):
  - purchase-order steps per day: `smartspare_procurement_purchase_orders_total` by `step`;
  - authorization: `smartspare_identity_rights_refreshed_total` by `cause` and `smartspare_identity_session_checks_total` by `result`;
  - catalogue imports per day: `smartspare_masterdata_imports_total` by `catalog` and `outcome`.
- `smartspare-messaging`: outbox lag and parked events per module, broker queue depth, dead letters and the broker's cumulative publish count. The broker panels fill when the broker metrics job runs: locally, start the `broker-metrics` resource in the Aspire dashboard ([BROKER.md](../../docs/operations/BROKER.md#broker-metrics-job)).
- `smartspare-forecasting`: the weekly pipeline (8m): time since the last succeeded run and training, whether the newest run failed, the promoted demand classes, and the run's duration per phase (p95, NFR02). The gauges come from the Forecasting service while it is awake and from its training and forecast-run jobs before they exit.
- `smartspare-free-tier`: active series (Grafana Cloud's `grafanacloud_instance_active_series`, locally Prometheus' head series).

**What the services export** (`MetricSelection` in ServiceDefaults, STAGE_10_PLAN R26): only what a dashboard or rule here reads. ASP.NET Core's `http.server.request.duration` (buckets 0.01–10 s with 2 s for the p95 rule; attributes route, method, status code, error type, scheme), `http.server.active_requests`, Kestrel's `kestrel.active_connections`, and every `SmartSpare.*` meter. Health probes are left out of the request metrics. A new panel or rule on another metric needs that metric added there first: `TelemetryContractTests` fails otherwise.

**Alert rules** (ADR 0018 §4, ADR 0023, ADR 0029 with amendments 3 and 4, STAGE_8_PLAN 8m): 11 rules in 4 groups. The monthly message quota has no rule: CloudAMQP e-mails at 70 % and 100 % of it ([ADR 0023](../../docs/adr/0023-message-quota-watched-by-cloudamqp.md)).

| Group | Rule | Condition |
|---|---|---|
| `smartspare-http` | 5xx rate per service | > 2 % for 5 minutes |
| | p95 latency per service | > 2 s for 10 minutes |
| `smartspare-messaging` | Outbox lag | Oldest pending event older than 5 minutes |
| | Dead letters | Any dead-lettered message |
| | Queued messages | > 5,000 for 5 minutes |
| | Archived hub in use | `smartspare_inventory_archived_hubs_in_use` > 0 in the last 15 minutes: an archived warehouse still has open Fleet records (ADR 0029) |
| | Expected receipt refused | `smartspare_inventory_refused_expected_receipts` > 0 in the last 15 minutes: a release parked because its hub is archived (ADR 0029 amendment 4) |
| `smartspare-forecasting` | Forecast run failed | `smartspare_forecast_latest_run_failed` = 1 in the last hour: the newest finished run failed; the next succeeded run clears it |
| | Weekly forecast run missing | The newest success any series of `smartspare_forecast_last_success_age_seconds` reported in the last 8 days is more than 8 days old, or no report for 8 days (alerts on no data): the Forecasting service and its jobs report when they run |
| `smartspare-platform` | Active series | > 8,000 for 15 minutes |
| | Warm-up failed | Any service not ready at the end of a `/warmup` call (`smartspare_gateway_warmup_failures_total`) |

Every rule reads a metric; none reads log levels. A warm-up finds sleeping services by design, so the resilience pipelines
of the gateway's two warm-up clients (`/warmup` and the session wake-up) log a refused connection or a timed-out attempt
at Warning, not Error (`WarmupEndpoint.ExpectedFailureSeverity`, STAGE_8_PLAN 15.44). Only a service that is still not
ready when the whole call ends counts for "Warm-up failed"; a cold start that answers within the call fires nothing.

The p95 rule doesn't yet exclude cold starts by a `cold_start` attribute; that comes with the measured cold start of stage 10 (#85).

Metric names are those of Prometheus' OTLP translation, for example `http_server_request_duration_seconds_count` with `job` = `service.name`, and `smartspare_outbox_oldest_pending_age_seconds`.
