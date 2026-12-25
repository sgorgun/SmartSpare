# Examples: reporting

Real exchanges of the `reporting` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/reporting.md).

## `GET /api/v1/reporting/audit`

**Typical: 200**

Request: `GET /api/v1/reporting/audit?table=test.audit_ledger_9d&record=868e4c7497b6&limit=2&cursor=639325185044715200.323`

Response: `200`

```json
{
  "entries": [
    {
      "id": 322,
      "occurredAt": "2026-12-10T16:54:04.47152+00:00",
      "action": "INSERT",
      "table": "test.audit_ledger_9d",
      "recordId": "868e4c7497b6",
      "changedColumns": [],
      "oldValues": null,
      "newValues": "{\"id\": 7, \"name\": \"A\"}",
      "reason": "created",
      "actor": null,
      "userName": null,
      "dbRole": "smartspare_migrator"
    }
  ],
  "nextCursor": null
}
```

**Error: 400**

Request: `GET /api/v1/reporting/audit?limit=500`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Limit": [
      "Entries per page are between 1 and 200."
    ]
  },
  "code": "Validation",
  "traceId": "442b864c6bd488765a03b4fd00986c77"
}
```

**Error: 403**

Request: `GET /api/v1/reporting/audit?table=test.audit_ledger_9d`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "6cf4373284051efd4bb1c9d36851c44f",
  "code": "SS-AUTH-004"
}
```

## `GET /api/v1/reporting/kpis`

**Typical: 200**

Request: `GET /api/v1/reporting/kpis`

Response: `200`

```json
{
  "kpis": [
    {
      "code": "KPI-01",
      "title": "Unit fill rate",
      "status": "NotMet",
      "value": 82.38,
      "unit": "%",
      "target": 92.0,
      "comparison": "AtLeast",
      "basis": "Share of demanded units served from stock in the peak season. The BA defines it for a simulated season, so the figure comes from the inventory simulation, never from this system's data.",
      "asOf": null,
      "sampleSize": null,
      "breakdown": [],
      "classesPassing": null,
      "classesDecided": null,
      "sourceId": null,
      "qualifier": "Simulated",
      "simulation": {
        "results": [
          {
            "label": "SmartSpare",
            "value": 82.38,
            "lower": 82.02,
            "upper": 82.74,
            "unit": "%",
            "stockValueMillionEur": 5.41,
            "status": "NotMet"
          },
          {
            "label": "Today's rules (AS-IS)",
            "value": 74.99,
            "lower": 74.48,
            "upper": 75.5,
            "unit": "%",
            "stockValueMillionEur": 5.7,
            "status": null
          },
          {
            "label": "SmartSpare minus today's rules",
            "value": 7.38,
            "lower": 7.1,
            "upper": 7.67,
            "unit": "points",
            "stockValueMillionEur": null,
            "status": null
          }
        ],
        "note": "The target is met only if the lower end of the interval reaches it.",
        "basis": "Simulated on ten generated datasets, not measured on this system's data. Mean with its 95 % interval. Pieces, peak months of year 1; every recommendation is accepted unchanged and on time."
      },
      "decisionModes": null
    },
    {
      "code": "KPI-02",
      "title": "Forecast accuracy",
      "status": "NoData",
      "value": null,
      "unit": "% lower RMSSE",
      "target": 10.0,
      "comparison": "AtLeast",
      "basis": "The served forecasting policy's RMSSE against the best of the BA's five statistical benchmarks, on the newest training's validation origins. Judged per demand class only: each class passes the 10 % gate or not, with no overall verdict.",
      "asOf": null,
      "sampleSize": null,
      "breakdown": [],
      "classesPassing": null,
      "classesDecided": null,
      "sourceId": null,
      "qualifier": null,
      "simulation": {
        "results": [
          {
            "label": "Fill rate with the served forecast",
            "value": 82.38,
            "lower": 82.02,
            "upper": 82.74,
            "unit": "%",
            "stockValueMillionEur": 5.41,
            "status": null
          },
          {
            "label": "Fill rate with the benchmark forecast",
            "value": 84.36,
            "lower": 83.93,
            "upper": 84.78,
            "unit": "%",
            "stockValueMillionEur": 5.81,
            "status": null
          },
          {
            "label": "Served minus benchmark",
            "value": -1.98,
            "lower": -2.18,
            "upper": -1.78,
            "unit": "points",
            "stockValueMillionEur": null,
            "status": "NotMet"
          }
        ],
        "note": "The BA's second condition: better accuracy without a lower fill rate. The BA sets no margin; the 0.5 points allowed here are our choice.",
        "basis": "Simulated on ten generated datasets, not measured on this system's data. Mean with its 95 % interval. Pieces, peak months of year 1."
      },
      "decisionModes": null
    },
    {
      "code": "KPI-03",
      "title": "Planning lead time",
      "status": "Met",
      "value": 3.0,
      "unit": "minutes",
      "target": 15.0,
      "comparison": "AtMost",
      "basis": "Computing time of the newest succeeded forecast run, named by its date and id: inputs, forecasts, stock levels and recommendations (training excluded). The planner's own work, such as reviewing and deciding the recommendations, is not included.",
      "asOf": "2026-12-25T16:20:15.969074+00:00",
      "sampleSize": 140,
      "breakdown": [],
      "classesPassing": null,
      "classesDecided": null,
      "sourceId": 4,
      "qualifier": "ComputingTimeOnly",
      "simulation": null,
      "decisionModes": null
    }
  ],
  "generatedAt": "2026-12-25T16:20:15.9678879+00:00"
}
```

**Error: 403**

Request: `GET /api/v1/reporting/kpis`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "10f890a645522e3c362fd50641bdd960",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/reporting/kpis`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6376119be3cc421eeb61bc09cd6e79c1",
  "code": "SS-AUTH-003"
}
```
