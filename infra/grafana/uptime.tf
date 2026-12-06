# The external uptime check of the public URL (README "Cloud (Azure)", penalty "application not reachable"; STAGE_8_PLAN
# 15.32 item 4c): Grafana Cloud Synthetic Monitoring sends GET <uptime_url> once an hour from one public probe and a rule
# alerts the owner through the contact point when it fails or stops reporting. About 720 executions a month, inside the
# free tier. Outside the always-on windows each check wakes the gateway (a few minutes of one 0.25 vCPU replica, inside the
# Container Apps free grant). Off unless uptime_url is set; Synthetic Monitoring is reached with its own access token and
# API URL (GRAFANA_SM_ACCESS_TOKEN, GRAFANA_SM_URL), never a variable default.

variable "uptime_url" {
  description = "Public URL to check once an hour (TF_VAR_uptime_url, the gateway's URL). Empty: no uptime check."
  type        = string
  default     = ""

  validation {
    condition     = var.uptime_url == "" || can(regex("^https://", var.uptime_url))
    error_message = "uptime_url is an https:// URL."
  }
}

variable "uptime_probe" {
  description = "Public Synthetic Monitoring probe that runs the check (nearest to North Europe's users)."
  type        = string
  default     = "Frankfurt"
}

locals {
  uptime = var.uptime_url == "" ? 0 : 1
}

data "grafana_synthetic_monitoring_probes" "public" {
  count = local.uptime
}

resource "grafana_synthetic_monitoring_check" "gateway" {
  count = local.uptime

  job       = "smartspare-gateway"
  target    = var.uptime_url
  enabled   = true
  frequency = 3600000 # once an hour
  timeout   = 60000   # a cold start of the gateway takes about 26 s
  probes    = [data.grafana_synthetic_monitoring_probes.public[0].probes[var.uptime_probe]]
  labels    = { system = "smartspare" }

  settings {
    http {
      method             = "GET"
      valid_status_codes = [200]
      fail_if_not_ssl    = true
    }
  }
}

# Fires when the check failed or no result arrived for 90 minutes (the check stopped), to the owner's contact point.
resource "grafana_rule_group" "uptime" {
  count = local.uptime

  name             = "smartspare-uptime"
  folder_uid       = grafana_folder.smartspare.uid
  interval_seconds = 300

  rule {
    uid            = "ss-uptime-gateway"
    name           = "SmartSpare public URL unreachable"
    condition      = "C"
    for            = "0s"
    no_data_state  = "Alerting"
    exec_err_state = "Alerting"
    labels         = { severity = "critical", system = "smartspare" }
    annotations = {
      summary     = "The hourly check of the public URL failed or stopped reporting."
      description = "Synthetic Monitoring check smartspare-gateway (${var.uptime_url}). Open the URL; see README \"Cloud (Azure)\"."
    }

    data {
      ref_id         = "A"
      datasource_uid = var.prometheus_datasource_uid
      model = jsonencode({
        refId   = "A"
        expr    = "min(min_over_time(probe_success{job=\"smartspare-gateway\"}[90m]))"
        instant = true
      })

      relative_time_range {
        from = 5400
        to   = 0
      }
    }

    data {
      ref_id         = "C"
      datasource_uid = "__expr__"
      model = jsonencode({
        refId      = "C"
        type       = "threshold"
        expression = "A"
        conditions = [{ evaluator = { type = "lt", params = [1] } }]
      })

      relative_time_range {
        from = 0
        to   = 0
      }
    }
  }
}
