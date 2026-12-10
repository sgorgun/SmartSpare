# Examples: forecasting

Real exchanges of the `forecasting` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/forecasting.md).

## `GET /api/v1/forecasting/models`

**Typical: 200**

Request: `GET /api/v1/forecasting/models`

Response: `200`

```json
[
  {
    "id": 4,
    "versionLabel": "v1.4",
    "algorithm": "fasttree",
    "demandClass": "LUMPY",
    "status": "rejected",
    "validationRmsse": 0.6216,
    "validationMase": 0.7464,
    "trainedAt": "2026-12-10T16:10:17.51019+00:00",
    "promotedAt": null,
    "isPinned": false,
    "modelSha256": "54aa101228ddd6b3fd4a135933bceacecfbb0117894248dc9829c8f9a002eea3",
    "seriesCount": 245,
    "mlShare": 0.5184,
    "smallSample": false
  },
  {
    "id": 3,
    "versionLabel": "v1.3",
    "algorithm": "fasttree",
    "demandClass": "INTERMITTENT",
    "status": "rejected",
    "validationRmsse": 0.6179,
    "validationMase": 0.7475,
    "trainedAt": "2026-12-10T16:10:17.51019+00:00",
    "promotedAt": null,
    "isPinned": false,
    "modelSha256": "54aa101228ddd6b3fd4a135933bceacecfbb0117894248dc9829c8f9a002eea3",
    "seriesCount": 646,
    "mlShare": 0.5573,
    "smallSample": false
  },
  {
    "id": 2,
    "versionLabel": "v1.2",
    "algorithm": "fasttree",
    "demandClass": "ERRATIC",
    "status": "active",
    "validationRmsse": 0.5918,
    "validationMase": 0.678,
    "trainedAt": "2026-12-10T16:10:17.51019+00:00",
    "promotedAt": "2026-12-10T16:10:17.945926+00:00",
    "isPinned": false,
    "modelSha256": "54aa101228ddd6b3fd4a135933bceacecfbb0117894248dc9829c8f9a002eea3",
    "seriesCount": 10,
    "mlShare": 0.7,
    "smallSample": true
  }
]
```

**Error: 401**

Request: `GET /api/v1/forecasting/models`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "4e9cfedc3fc53c96a2e771bb22410b35",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/models/{id}`

**Typical: 200**

Request: `GET /api/v1/forecasting/models/1`

Response: `200`

```json
{
  "version": {
    "id": 1,
    "versionLabel": "v1.1",
    "algorithm": "fasttree",
    "demandClass": "SMOOTH",
    "status": "rejected",
    "validationRmsse": 0.8399,
    "validationMase": 0.9028,
    "trainedAt": "2026-12-10T16:10:17.51019+00:00",
    "promotedAt": null,
    "isPinned": false,
    "modelSha256": "54aa101228ddd6b3fd4a135933bceacecfbb0117894248dc9829c8f9a002eea3",
    "seriesCount": 5,
    "mlShare": 0.4,
    "smallSample": true
  },
  "hyperparameters": "{\"Seed\": 2026, \"Trees\": 500, \"Leaves\": 64, \"Features\": \"All\", \"LearningRate\": 0.0655, \"TweediePower\": 1.86, \"MinExamplesPerLeaf\": 40}",
  "trainingFrom": "2024-12-09",
  "trainingTo": "2026-08-16",
  "testFrom": "2026-08-17",
  "testTo": "2026-12-06",
  "pinnedBy": null,
  "pinnedAt": null,
  "benchmarks": [
    {
      "method": "croston",
      "originSet": "nested",
      "seriesCount": 3,
      "rmsse": 0.7899,
      "mase": 0.8418,
      "bias": -0.4106
    },
    {
      "method": "tsb_fasttree",
      "originSet": "nested",
      "seriesCount": 3,
      "rmsse": 0.7908,
      "mase": 0.8406,
      "bias": -0.3759
    },
    {
      "method": "fasttree",
      "originSet": "nested",
      "seriesCount": 3,
      "rmsse": 0.8005,
      "mase": 0.8839,
      "bias": -0.2645
    }
  ],
  "methodChoices": [
    {
      "method": "croston",
      "series": 2,
      "byClassFallback": 0,
      "share": 0.4,
      "usesModel": false
    },
    {
      "method": "sba",
      "series": 1,
      "byClassFallback": 0,
      "share": 0.2,
      "usesModel": false
    },
    {
      "method": "fasttree",
      "series": 1,
      "byClassFallback": 0,
      "share": 0.2,
      "usesModel": true
    }
  ],
  "reproducibility": {
    "gitCommit": "b3121373088a69ca901c06b9ce03c2bd43216925",
    "dataSha256": "9475b3d1c70455f86aa9830707317a2befc1389f5a0ba51ea77b2dd0fe0550e1",
    "seed": 2026
  },
  "featureImportance": [
    {
      "feature": "MeanSeason",
      "rank": 1,
      "rmseIncrease": 4.5559,
      "rmseIncreaseStd": 0.0626
    },
    {
      "feature": "NonZeroRateSeason",
      "rank": 2,
      "rmseIncrease": 3.0292,
      "rmseIncreaseStd": 0.6084
    },
    {
      "feature": "NonZeroRate13",
      "rank": 3,
      "rmseIncrease": 2.5492,
      "rmseIncreaseStd": 0.874
    }
  ],
  "gatePassed": false
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/models/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "239760000f5aa59649ca485bf3691c4b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/models/{id}/series`

**Typical: 200**

Request: `GET /api/v1/forecasting/models/1/series`

Response: `200`

```json
[
  {
    "hub": "VLN",
    "groupId": 201,
    "oemPartNumber": "CP-4821",
    "demandClass": "SMOOTH",
    "method": "sba",
    "fallbackMethod": "sba",
    "validationRmsse": 0.3653
  },
  {
    "hub": "KLP",
    "groupId": 196,
    "oemPartNumber": "3370196",
    "demandClass": "SMOOTH",
    "method": "fasttree",
    "fallbackMethod": "croston",
    "validationRmsse": 0.8443
  },
  {
    "hub": "SIA",
    "groupId": 63,
    "oemPartNumber": "RE500063",
    "demandClass": "SMOOTH",
    "method": "tsb_fasttree",
    "fallbackMethod": "sba",
    "validationRmsse": 0.6661
  }
]
```

**Error: 401**

Request: `GET /api/v1/forecasting/models/1/series`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "5abac35f25318571551fffea1bcf5262",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/policy`

**Typical: 200**

Request: `GET /api/v1/forecasting/policy`

Response: `200`

```json
{
  "serviceLevel": 0.975,
  "z": 1.96,
  "reviewWeeks": 2,
  "horizonWeeks": 8,
  "updatedAt": "2026-12-10T16:08:14.120751+00:00",
  "version": "2061"
}
```

**Error: 403**

Request: `GET /api/v1/forecasting/policy`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "54ffa4e9cfb8db264f68035b2593d3ce",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/policy`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "eb70c8f339c1f34028e07a4e132abd65",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/recommendations`

**Typical: 200**

Request: `GET /api/v1/forecasting/recommendations?search=CP-4821&hub=PNV&take=5`

Response: `200`

```json
[
  {
    "id": 485,
    "kind": "Transfer",
    "status": "Accepted",
    "createdAt": "2026-12-10T16:10:21.57111+00:00",
    "warehouseId": 5,
    "hub": "PNV",
    "partId": 201,
    "oemPartNumber": "CP-4821",
    "description": "Heavy-duty straw chopper blade",
    "brand": "CLAAS",
    "baseDemand": 2.318,
    "maintenance": 0.0,
    "leadTimeBuffer": 11.258,
    "safetyStock": 4.0,
    "netPosition": -11.576,
    "recommendedQuantity": 12.0,
    "donorHub": "KLP",
    "supplierId": null,
    "noSupplier": false,
    "estimatedCostEur": 45.0,
    "savingEur": 417.0,
    "awaitingFulfilment": false,
    "version": "2015"
  }
]
```

**Error: 401**

Request: `GET /api/v1/forecasting/recommendations`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a0cae7818cd9bde6b65bc6fb3c85098d",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/recommendations/{id}/explanation`

**Typical: 200**

Request: `GET /api/v1/forecasting/recommendations/532/explanation`

Response: `200`

```json
{
  "id": 532,
  "kind": "Purchase",
  "status": "Open",
  "createdAt": "2026-12-10T16:11:03.786031+00:00",
  "runId": 1,
  "modelVersion": "v1.1",
  "hub": "VLN",
  "partId": 1,
  "oemPartNumber": "3370001",
  "description": "Cab filters - heavy duty",
  "brand": "LEMKEN",
  "drivers": [
    {
      "code": "a",
      "name": "Base demand over the review period",
      "quantity": 1.0,
      "sharePercent": 100.0
    },
    {
      "code": "b",
      "name": "Maintenance reserve over review period and lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    },
    {
      "code": "c",
      "name": "Lead-time buffer: base demand during the lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    }
  ],
  "totalRequirement": 1.0,
  "available": 0.0,
  "inTransit": 0.0,
  "netPosition": -1.0,
  "shortage": null,
  "recommendedQuantity": 1.0,
  "method": {
    "method": "tsb",
    "demandClass": "INTERMITTENT",
    "gatePassed": false,
    "seriesValidationRmsse": 0.0073,
    "classRmsse": 0.6364,
    "runnerUp": "fasttree",
    "runnerUpRmsse": 0.6179,
    "bestBenchmark": "ses",
    "bestBenchmarkRmsse": 0.6459
  },
  "policy": {
    "leadTimeWeeks": 3.143,
    "leadTimeSource": "supplier",
    "z": 1.645,
    "reviewWeeks": 1,
    "sigma": 0.393,
    "safetyStockSource": "computed"
  },
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-14",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-21",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    }
  ],
  "history": [
    {
      "weekStart": "2026-06-29",
      "quantity": 1.0
    }
  ],
  "maintenance": [],
  "source": {
    "donorHub": null,
    "transitHours": null,
    "supplierId": 4,
    "noSupplier": false,
    "moq": null,
    "packSize": null,
    "unitPriceEur": null,
    "estimatedCostEur": 1.0,
    "alternativeCostEur": null,
    "savingEur": null
  },
  "finalQuantity": null,
  "decisionReason": null,
  "decidedAt": null,
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": false,
  "version": "2841"
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/recommendations/1/explanation`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "0e1d030e2ccedef82ec7ff5306609379",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/runs`

**Typical: 200**

Request: `GET /api/v1/forecasting/runs`

Response: `200`

```json
[
  {
    "id": 1,
    "status": "Succeeded",
    "triggeredBy": "scheduler",
    "requestedAt": "2026-12-10T16:10:18.800597+00:00",
    "finishedAt": "2026-12-10T16:10:21.73074+00:00",
    "firstWeek": "2026-12-07",
    "seriesCount": 906,
    "inputsAsOf": "2026-12-10T16:10:18.814293+00:00",
    "recommendations": 534,
    "readMs": 274,
    "featuresMs": 16.7,
    "inferenceMs": 47.2,
    "planMs": 16.8,
    "writeMs": 444.4,
    "error": null
  }
]
```

**Error: 401**

Request: `GET /api/v1/forecasting/runs`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "4ee690744930352f13a121e5610cb573",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/runs/{id}`

**Typical: 200**

Request: `GET /api/v1/forecasting/runs/1`

Response: `200`

```json
{
  "id": 1,
  "status": "Running",
  "triggeredBy": "scheduler",
  "requestedAt": "2026-12-10T16:08:00.332078+00:00",
  "startedAt": "2026-12-10T16:08:00.332078+00:00",
  "finishedAt": null,
  "attempts": 1,
  "horizonWeeks": 12,
  "firstWeek": "2026-12-07",
  "seriesCount": null,
  "error": null
}
```

**Error: 404**

Request: `GET /api/v1/forecasting/runs/999999999`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The forecast run does not exist.",
  "code": "Forecasting.RunNotFound",
  "traceId": "2e2817dd80f36bedcfdb89a6885fdfe9"
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/runs/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "645f18eabd08d8e33bec06a7b4aa7d43",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/series`

**Typical: 200**

Request: `GET /api/v1/forecasting/series?warehouseId=1&partId=1`

Response: `200`

```json
{
  "warehouseId": 1,
  "hub": "VLN",
  "partId": 1,
  "oemPartNumber": "3370001",
  "description": "Cab filters - heavy duty",
  "runId": 1,
  "method": "tsb",
  "demandClass": "INTERMITTENT",
  "sigma": 0.393,
  "pooled": false,
  "groupId": 1,
  "safetyStock": 1.315,
  "reorderPoint": 1.319,
  "history": [
    {
      "weekStart": "2026-06-29",
      "demand": 1.0,
      "plannedKits": 0.0
    }
  ],
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-14",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-21",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    }
  ]
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/series?warehouseId=1&partId=1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "57755eb64a4ff2e947b58c4e889ee68d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/models/{id}/pin`

**Error: 401**

Request: `POST /api/v1/forecasting/models/1/pin`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d4fd75566acf9452e6ec0e5ca81bee9c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/models/{id}/unpin`

**Error: 401**

Request: `POST /api/v1/forecasting/models/1/unpin`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "213c3f711c4d1d3053f1aea0bb2b4fc2",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/predictions`

**Error: 409**

Request: `POST /api/v1/forecasting/predictions`

```json
{
  "weeks": [
    1,
    0,
    2
  ],
  "hub": null,
  "category": null,
  "leadTimeWeeks": null
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "No training has stored its results yet, so there is no model or class baseline to forecast with. Run the training (forecasting.train) first.",
  "code": "Forecasting.NoTraining",
  "traceId": "d819d863c501663d1c6e24c88d113d49"
}
```

**Error: 400**

Request: `POST /api/v1/forecasting/predictions`

```json
{
  "weeks": [
    2,
    -1
  ],
  "hub": null,
  "category": null,
  "leadTimeWeeks": null
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Request.Weeks[1]": [
      "Each week's demand is a quantity from 0 to 1,000,000; a negative quantity is not demand."
    ]
  },
  "code": "Validation",
  "traceId": "72234ea5299684cbd71557574e05acf2"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/accept`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/532/accept` with `If-Match: "2841"`

Response: `200`

```json
{
  "id": 532,
  "kind": "Purchase",
  "status": "Accepted",
  "createdAt": "2026-12-10T16:11:03.786031+00:00",
  "runId": 1,
  "modelVersion": "v1.1",
  "hub": "VLN",
  "partId": 1,
  "oemPartNumber": "3370001",
  "description": "Cab filters - heavy duty",
  "brand": "LEMKEN",
  "drivers": [
    {
      "code": "a",
      "name": "Base demand over the review period",
      "quantity": 1.0,
      "sharePercent": 100.0
    },
    {
      "code": "b",
      "name": "Maintenance reserve over review period and lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    },
    {
      "code": "c",
      "name": "Lead-time buffer: base demand during the lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    }
  ],
  "totalRequirement": 1.0,
  "available": 0.0,
  "inTransit": 0.0,
  "netPosition": -1.0,
  "shortage": null,
  "recommendedQuantity": 1.0,
  "method": {
    "method": "tsb",
    "demandClass": "INTERMITTENT",
    "gatePassed": false,
    "seriesValidationRmsse": 0.0073,
    "classRmsse": 0.6364,
    "runnerUp": "fasttree",
    "runnerUpRmsse": 0.6179,
    "bestBenchmark": "ses",
    "bestBenchmarkRmsse": 0.6459
  },
  "policy": {
    "leadTimeWeeks": 3.143,
    "leadTimeSource": "supplier",
    "z": 1.645,
    "reviewWeeks": 1,
    "sigma": 0.393,
    "safetyStockSource": "computed"
  },
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-14",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    },
    {
      "weekStart": "2026-12-21",
      "base": 0.001,
      "maintenance": 0.0,
      "total": 0.001,
      "lower": 0.0,
      "upper": 1.001
    }
  ],
  "history": [
    {
      "weekStart": "2026-06-29",
      "quantity": 1.0
    }
  ],
  "maintenance": [],
  "source": {
    "donorHub": null,
    "transitHours": null,
    "supplierId": 4,
    "noSupplier": false,
    "moq": null,
    "packSize": null,
    "unitPriceEur": null,
    "estimatedCostEur": 1.0,
    "alternativeCostEur": null,
    "savingEur": null
  },
  "finalQuantity": 1.0,
  "decisionReason": null,
  "decidedAt": "2026-12-10T16:11:04.573599+00:00",
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": true,
  "version": "2842"
}
```

**Error: 409**

Request: `POST /api/v1/forecasting/recommendations/533/accept` with `If-Match: "2851"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The recommendation is already rejected; only an open one can be decided.",
  "code": "SS300",
  "traceId": "e3f55fdb3fb4cc82c9a24a89fd12ee26"
}
```

**Error: 400**

Request: `POST /api/v1/forecasting/recommendations/533/accept`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Send the version you read as If-Match, so a concurrent change is not overwritten.",
  "code": "Catalog.VersionRequired",
  "traceId": "e967d66b144dc932991d9539382bac87"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/override`

**Error: 401**

Request: `POST /api/v1/forecasting/recommendations/1/override`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "71ae68949ba0b6869f86c85d5ee3a742",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/reject`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/533/reject` with `If-Match: "2850"`

```json
{
  "reason": "Covered by a customer return."
}
```

Response: `200`

```json
{
  "id": 533,
  "kind": "Transfer",
  "status": "Rejected",
  "createdAt": "2026-12-10T16:11:06.095518+00:00",
  "runId": 1,
  "modelVersion": "v1.1",
  "hub": "KNS",
  "partId": 232,
  "oemPartNumber": "91000005",
  "description": "Transmission oil CNH",
  "brand": "NH",
  "drivers": [
    {
      "code": "a",
      "name": "Base demand over the review period",
      "quantity": 1.0,
      "sharePercent": 100.0
    },
    {
      "code": "b",
      "name": "Maintenance reserve over review period and lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    },
    {
      "code": "c",
      "name": "Lead-time buffer: base demand during the lead time",
      "quantity": 0.0,
      "sharePercent": 0.0
    }
  ],
  "totalRequirement": 1.0,
  "available": 0.0,
  "inTransit": 0.0,
  "netPosition": -1.0,
  "shortage": null,
  "recommendedQuantity": 1.0,
  "method": {
    "method": null,
    "demandClass": null,
    "gatePassed": false,
    "seriesValidationRmsse": null,
    "classRmsse": null,
    "runnerUp": null,
    "runnerUpRmsse": null,
    "bestBenchmark": null,
    "bestBenchmarkRmsse": null
  },
  "policy": {
    "leadTimeWeeks": 7.0,
    "leadTimeSource": "supplier",
    "z": 1.645,
    "reviewWeeks": 1,
    "sigma": 0.0,
    "safetyStockSource": "computed"
  },
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 0.0,
      "maintenance": 191.304,
      "total": 191.304,
      "lower": 191.304,
      "upper": 191.304
    },
    {
      "weekStart": "2026-12-14",
      "base": 0.0,
      "maintenance": 0.0,
      "total": 0.0,
      "lower": 0.0,
      "upper": 0.0
    },
    {
      "weekStart": "2026-12-21",
      "base": 0.0,
      "maintenance": 47.826,
      "total": 47.826,
      "lower": 47.826,
      "upper": 47.826
    }
  ],
  "history": [
    {
      "weekStart": "2026-08-03",
      "quantity": 0.0
    }
  ],
  "maintenance": [
    {
      "weekStart": "2026-12-07",
      "source": "projected",
      "quantity": 191.304,
      "machineCount": 4
    },
    {
      "weekStart": "2026-12-21",
      "source": "projected",
      "quantity": 47.826,
      "machineCount": 1
    },
    {
      "weekStart": "2027-01-04",
      "source": "projected",
      "quantity": 47.826,
      "machineCount": 1
    }
  ],
  "source": {
    "donorHub": "VLN",
    "transitHours": null,
    "supplierId": null,
    "noSupplier": false,
    "moq": null,
    "packSize": null,
    "unitPriceEur": null,
    "estimatedCostEur": 10.0,
    "alternativeCostEur": null,
    "savingEur": null
  },
  "finalQuantity": null,
  "decisionReason": "Covered by a customer return.",
  "decidedAt": "2026-12-10T16:11:06.938901+00:00",
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": false,
  "version": "2851"
}
```

**Error: 400**

Request: `POST /api/v1/forecasting/recommendations/533/reject` with `If-Match: "2850"`

```json
{
  "reason": ""
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Reason": [
      "Say why the recommendation is rejected."
    ]
  },
  "code": "Validation",
  "traceId": "6e1b41d9ab91101d4214e26cae771a19"
}
```

**Error: 401**

Request: `POST /api/v1/forecasting/recommendations/1/reject`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "9e77e3aafc3ee10ecc56256cab8eaa13",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/runs`

**Typical: 202**

Request: `POST /api/v1/forecasting/runs`

Response: `202` with `Location: /api/v1/forecasting/runs/1`

```json
{
  "id": 1,
  "status": "Running",
  "triggeredBy": "scheduler",
  "requestedAt": "2026-12-10T16:08:00.332078+00:00",
  "startedAt": "2026-12-10T16:08:00.332078+00:00",
  "finishedAt": null,
  "attempts": 1,
  "horizonWeeks": 12,
  "firstWeek": "2026-12-07",
  "seriesCount": null,
  "error": null
}
```

**Error: 403**

Request: `POST /api/v1/forecasting/runs`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "4f8fc3f0b493b8233bb6fdcc0f01aa4e",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `POST /api/v1/forecasting/runs`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ef1e17df788e4fa8b57a003cfc00da1e",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/forecasting/policy`

**Typical: 200**

Request: `PUT /api/v1/forecasting/policy` with `If-Match: "2049"`

```json
{
  "serviceLevel": 0.975,
  "reviewWeeks": 2,
  "horizonWeeks": 8
}
```

Response: `200`

```json
{
  "serviceLevel": 0.975,
  "z": 1.96,
  "reviewWeeks": 2,
  "horizonWeeks": 8,
  "updatedAt": "2026-12-10T16:08:14.120751+00:00",
  "version": "2061"
}
```

**Error: 409**

Request: `PUT /api/v1/forecasting/policy` with `If-Match: "2049"`

```json
{
  "serviceLevel": 0.9,
  "reviewWeeks": 1,
  "horizonWeeks": 12
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "b47daf79b0c31fd602dcc15130026693"
}
```

**Error: 400**

Request: `PUT /api/v1/forecasting/policy`

```json
{
  "serviceLevel": 0.975,
  "reviewWeeks": 1,
  "horizonWeeks": 12
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Send the version you read as If-Match, so a concurrent change is not overwritten.",
  "code": "Catalog.VersionRequired",
  "traceId": "33ecf5049b4d0a1d47458812a825d4af"
}
```
