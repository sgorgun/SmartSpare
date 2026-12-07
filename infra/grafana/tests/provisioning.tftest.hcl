# What would be provisioned, planned against a mock provider: no stack and no credentials needed (CI, grafana.yml).
mock_provider "grafana" {}

variables {
  alert_email = "alerts@example.com"
}

run "dashboards_and_rules_of_infra_observability" {
  command = plan

  assert {
    condition     = length(grafana_dashboard.smartspare) == 6
    error_message = "Every dashboard of infra/observability/dashboards is provisioned."
  }

  assert {
    condition     = length(grafana_rule_group.smartspare) == 4 && sum([for g in grafana_rule_group.smartspare : length(g.rule)]) == 11
    error_message = "The 11 rules in 4 groups of ADR 0018 §4, ADR 0023, ADR 0029 (archived hub in use, refused expected receipt) and STAGE_8_PLAN 8m (forecast run failed or missing)."
  }

  assert {
    condition     = alltrue(flatten([for g in grafana_rule_group.smartspare : [for r in g.rule : [for d in r.data : contains(["grafanacloud-prom", "grafanacloud-usage", "__expr__"], d.datasource_uid)]]]))
    error_message = "Every query uses the stack's data sources, never the local uids."
  }

  assert {
    condition     = !strcontains(grafana_dashboard.smartspare["smartspare-free-tier.json"].config_json, "\"uid\": \"prometheus\"") && strcontains(grafana_dashboard.smartspare["smartspare-free-tier.json"].config_json, "grafanacloud-usage")
    error_message = "Dashboards point at the stack's data sources."
  }

  assert {
    condition     = length(grafana_contact_point.smartspare.telegram) == 0 && length(grafana_rule_group.test) == 0
    error_message = "Without a bot token: e-mail only, and no test alert unless asked for."
  }

  assert {
    condition     = length(grafana_synthetic_monitoring_check.gateway) == 0 && length(grafana_rule_group.uptime) == 0
    error_message = "No uptime check unless uptime_url is set."
  }
}

run "telegram_and_test_alert_when_asked_for" {
  command = plan

  variables {
    telegram_bot_token = "123456:mock"
    telegram_chat_id   = "-1001234567890"
    test_alert         = true
  }

  assert {
    condition     = length(grafana_contact_point.smartspare.telegram) == 1 && length(grafana_rule_group.test) == 1
    error_message = "A bot token adds Telegram; test_alert adds the always-firing rule."
  }
}

run "uptime_check_when_a_url_is_given" {
  command = plan

  variables {
    uptime_url = "https://gateway.example.azurecontainerapps.io/"
  }

  override_data {
    target = data.grafana_synthetic_monitoring_probes.public[0]
    values = { probes = { Frankfurt = 7 } }
  }

  assert {
    condition     = length(grafana_synthetic_monitoring_check.gateway) == 1 && grafana_synthetic_monitoring_check.gateway[0].frequency == 3600000 && contains(grafana_synthetic_monitoring_check.gateway[0].probes, 7)
    error_message = "One hourly HTTP check of the URL from the Frankfurt probe."
  }

  assert {
    condition     = length(grafana_rule_group.uptime) == 1 && grafana_rule_group.uptime[0].rule[0].no_data_state == "Alerting"
    error_message = "The uptime rule alerts on a failed check and when results stop."
  }
}
