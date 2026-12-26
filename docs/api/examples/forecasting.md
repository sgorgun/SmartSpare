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
    "trainedAt": "2026-12-10T17:00:48.603864+00:00",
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
    "trainedAt": "2026-12-10T17:00:48.603864+00:00",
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
    "trainedAt": "2026-12-10T17:00:48.603864+00:00",
    "promotedAt": "2026-12-10T17:00:49.178416+00:00",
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
  "traceId": "e15123732fa2d5e40f2afa3ff3cefcc8",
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
    "trainedAt": "2026-12-10T17:00:48.603864+00:00",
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
    "gitCommit": "bdad603e210a460443f0ca1577fa8e0ce09705ab",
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
  "traceId": "aa0dde203cad50180448d3be91e69091",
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
  "traceId": "8ae2c4b15bf9701e5628568eb2a4da3a",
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
  "updatedAt": "2026-12-10T16:57:35.982602+00:00",
  "version": "2077"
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
  "traceId": "199878667f9b3943afdd52cb6f6deb4d",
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
  "traceId": "a958b41f4f8dd95418e34a1e0f13ac66",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/recommendations`

**Typical: 200**

Request: `GET /api/v1/forecasting/recommendations?status=open&supplierId=4&take=1`

Response: `200`

```json
[
  {
    "id": 652,
    "kind": "Purchase",
    "status": "Open",
    "createdAt": "2026-12-25T16:22:42.458193+00:00",
    "warehouseId": 1,
    "hub": "VLN",
    "partId": 1,
    "oemPartNumber": "3370001",
    "description": "Cab filters - heavy duty",
    "brand": "LEMKEN",
    "baseDemand": 1.0,
    "maintenance": 0.0,
    "leadTimeBuffer": 0.0,
    "safetyStock": 0.0,
    "netPosition": -1.0,
    "recommendedQuantity": 1.0,
    "donorHub": null,
    "supplierId": 4,
    "noSupplier": false,
    "estimatedCostEur": null,
    "savingEur": null,
    "awaitingFulfilment": false,
    "version": "3155",
    "batchRefusal": "NoEurPrice"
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
  "traceId": "b652bca3c53dbfce68f5582a41a1517f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/recommendations/accept-batch/preview`

**Typical: 200**

Request: `GET /api/v1/forecasting/recommendations/accept-batch/preview?search=3370001`

Response: `200`

```json
{
  "lines": 3,
  "suppliers": 1,
  "totalEur": 37.5,
  "items": [
    {
      "id": 643,
      "version": "3125",
      "oemPartNumber": "3370001",
      "hub": "VLN"
    },
    {
      "id": 647,
      "version": "3130",
      "oemPartNumber": "3370001",
      "hub": "VLN"
    },
    {
      "id": 651,
      "version": "3154",
      "oemPartNumber": "3370001",
      "hub": "VLN"
    }
  ],
  "leftOut": [
    {
      "id": 648,
      "oemPartNumber": "3370001",
      "hub": "VLN",
      "reason": "NoEurPrice"
    },
    {
      "id": 649,
      "oemPartNumber": "3370001",
      "hub": "VLN",
      "reason": "NoSupplier"
    },
    {
      "id": 650,
      "oemPartNumber": "3370001",
      "hub": "VLN",
      "reason": "Transfer"
    }
  ]
}
```

**Error: 403**

Request: `GET /api/v1/forecasting/recommendations/accept-batch/preview`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "f5936aea574617575e62719adf75f87c",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/forecasting/recommendations/accept-batch/preview`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "66b75740ffa4841663849b9499ccd2e8",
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
  "createdAt": "2026-12-10T17:01:56.878134+00:00",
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
  "version": "2926"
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
  "traceId": "8ed8ab5866571079a1ee850399a4598a",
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
    "requestedAt": "2026-12-10T17:00:49.482697+00:00",
    "finishedAt": "2026-12-10T17:00:52.716592+00:00",
    "firstWeek": "2026-12-07",
    "seriesCount": 906,
    "inputsAsOf": "2026-12-10T17:00:49.499715+00:00",
    "recommendations": 534,
    "readMs": 359.6,
    "featuresMs": 35.7,
    "inferenceMs": 62.5,
    "planMs": 21.5,
    "writeMs": 580.6,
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
  "traceId": "011e442a00a6c540ed660b3eb220a842",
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
  "requestedAt": "2026-12-10T16:57:34.704641+00:00",
  "startedAt": "2026-12-10T16:57:34.704641+00:00",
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
  "traceId": "b05a056a78b853081b7796986e7cae36"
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
  "traceId": "cdb12a78de1b0c5b11ee9aa5fe9c88c8",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/forecasting/series`

**Typical: 200**

Request: `GET /api/v1/forecasting/series?warehouseId=77&partId=-7701`

Response: `200`

```json
{
  "warehouseId": 77,
  "hub": null,
  "partId": -7701,
  "oemPartNumber": null,
  "description": null,
  "runId": null,
  "method": null,
  "demandClass": null,
  "sigma": null,
  "pooled": false,
  "groupId": null,
  "safetyStock": null,
  "reorderPoint": null,
  "history": [
    {
      "weekStart": "2026-11-09",
      "demand": 3.0,
      "plannedKits": 0.0
    },
    {
      "weekStart": "2026-11-16",
      "demand": 0,
      "plannedKits": 0
    },
    {
      "weekStart": "2026-11-23",
      "demand": 0,
      "plannedKits": 0
    }
  ],
  "forecast": []
}
```

**Error: 404**

Request: `GET /api/v1/forecasting/series?warehouseId=77&partId=-7799`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "Forecasting knows no demand and no forecast of this part at this hub.",
  "code": "Forecasting.SeriesNotFound",
  "traceId": "2caf28a1fbf211a4afe3edd19bd58a86"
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
  "traceId": "f82398ea2ad1cc8511bd599f8d641890",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/models/{id}/pin`

**Typical: 204**

Request: `POST /api/v1/forecasting/models/4/pin`

```json
{
  "reason": "Kept for the audit of December"
}
```

Response: `204`, no body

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
  "traceId": "b7d861ebe3d26b4b979998c3da40eb81",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/models/{id}/unpin`

**Typical: 204**

Request: `POST /api/v1/forecasting/models/4/unpin`

```json
{
  "reason": "The audit no longer needs it"
}
```

Response: `204`, no body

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
  "traceId": "e0da07141a18bb270d1b916c9cc8a101",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/predictions`

**Typical: 200**

Request: `POST /api/v1/forecasting/predictions`

```json
{
  "weeks": [
    0,
    2,
    1
  ],
  "hub": "PNV",
  "category": null,
  "leadTimeWeeks": 2
}
```

Response: `200`

```json
{
  "demandClass": "Intermittent",
  "method": "tsb",
  "servedBy": "the class's best baseline: the gate has not promoted the model for this demand class",
  "weeks": [
    {
      "week": 1,
      "weekStart": "2026-12-07",
      "forecast": 0.94,
      "lower": 0.028,
      "upper": 1.94
    },
    {
      "week": 2,
      "weekStart": "2026-12-14",
      "forecast": 0.94,
      "lower": 0.028,
      "upper": 1.94
    },
    {
      "week": 3,
      "weekStart": "2026-12-21",
      "forecast": 0.94,
      "lower": 0.028,
      "upper": 1.94
    }
  ],
  "plan": {
    "leadTimeWeeks": 2,
    "serviceLevel": 0.95,
    "reviewWeeks": 1,
    "meanWeeklyDemand": 0.94,
    "safetyStock": 1.12,
    "reorderPoint": 3.001
  },
  "comparison": {
    "label": "not promoted by the gate — for comparison",
    "promoted": false,
    "modelVersionId": 1,
    "model": [
      0.534,
      0.51,
      0.519
    ],
    "tsbModelMean": [
      0.737,
      0.725,
      0.73
    ]
  },
  "limitations": [
    "The model sees no peer demand for a typed-in series: the demand of other parts of the same hub and category is unknown to it.",
    "The brand is unknown, so the model treats the series as a part without a brand.",
    "No category was given, so the model treats the category as unknown."
  ]
}
```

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
  "traceId": "d4a2b1c30f3621d9d62b369dade47e2e"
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
  "traceId": "f00ed4ed97a9106f51a6ce30557677c1"
}
```

## `POST /api/v1/forecasting/recommendations/accept-batch`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/accept-batch`

```json
{
  "items": [
    {
      "id": 642,
      "version": "2506"
    }
  ]
}
```

Response: `200`

```json
{
  "accepted": 1,
  "refused": 0,
  "results": [
    {
      "id": 642,
      "accepted": true,
      "code": null,
      "message": null
    }
  ]
}
```

**Error: 400**

Request: `POST /api/v1/forecasting/recommendations/accept-batch`

```json
{
  "items": []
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
    "Items": [
      "Choose at least one purchase."
    ]
  },
  "code": "Validation",
  "traceId": "514754cdce7e738fd4d46415cb95edcd"
}
```

**Error: 403**

Request: `POST /api/v1/forecasting/recommendations/accept-batch`

```json
{
  "items": [
    {
      "id": 644,
      "version": "3126"
    }
  ]
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "8bd84523967bb07e50da204cc76d801d",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/accept`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/532/accept` with `If-Match: "2926"`

Response: `200`

```json
{
  "id": 532,
  "kind": "Purchase",
  "status": "Accepted",
  "createdAt": "2026-12-10T17:01:56.878134+00:00",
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
  "decidedAt": "2026-12-10T17:01:57.887841+00:00",
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": true,
  "version": "2927"
}
```

**Error: 409**

Request: `POST /api/v1/forecasting/recommendations/533/accept` with `If-Match: "2936"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The recommendation is already rejected; only an open one can be decided.",
  "code": "SS300",
  "traceId": "8e870287de4b3d8b37879c07c9ca9874"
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
  "traceId": "1dc9d2c4005d57d9eb60305603448422"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/override`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/527/override` with `If-Match: "2013"`

```json
{
  "quantity": 4.0,
  "reason": "One more for the open service order"
}
```

Response: `200`

```json
{
  "id": 527,
  "kind": "Transfer",
  "status": "Overridden",
  "createdAt": "2026-12-10T17:00:52.493996+00:00",
  "runId": 1,
  "modelVersion": "v1.1",
  "hub": "UTN",
  "partId": 228,
  "oemPartNumber": "91000001",
  "description": "Engine oil filter CR/T7",
  "brand": "NH",
  "drivers": [
    {
      "code": "a",
      "name": "Base demand over the review period",
      "quantity": 1.637,
      "sharePercent": 8.0
    },
    {
      "code": "b",
      "name": "Maintenance reserve over review period and lead time",
      "quantity": 2.369,
      "sharePercent": 11.5
    },
    {
      "code": "c",
      "name": "Lead-time buffer: base demand during the lead time",
      "quantity": 10.522,
      "sharePercent": 51.2
    }
  ],
  "totalRequirement": 20.539,
  "available": 18.0,
  "inTransit": 0.0,
  "netPosition": -2.539,
  "shortage": 3.0,
  "recommendedQuantity": 3.0,
  "method": {
    "method": "croston",
    "demandClass": "LUMPY",
    "gatePassed": false,
    "seriesValidationRmsse": 0.9594,
    "classRmsse": 0.6664,
    "runnerUp": "fasttree",
    "runnerUpRmsse": 0.6216,
    "bestBenchmark": "ses",
    "bestBenchmarkRmsse": 0.6447
  },
  "policy": {
    "leadTimeWeeks": 6.429,
    "leadTimeSource": "supplier",
    "z": 1.645,
    "reviewWeeks": 1,
    "sigma": 1.341,
    "safetyStockSource": "computed"
  },
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 1.637,
      "maintenance": 1.579,
      "total": 3.216,
      "lower": 1.692,
      "upper": 5.519
    },
    {
      "weekStart": "2026-12-14",
      "base": 1.637,
      "maintenance": 0.0,
      "total": 1.637,
      "lower": 0.113,
      "upper": 3.94
    },
    {
      "weekStart": "2026-12-21",
      "base": 1.637,
      "maintenance": 0.0,
      "total": 1.637,
      "lower": 0.113,
      "upper": 3.94
    }
  ],
  "history": [
    {
      "weekStart": "2026-06-08",
      "quantity": 3.0
    },
    {
      "weekStart": "2026-06-15",
      "quantity": 4.0
    },
    {
      "weekStart": "2026-06-22",
      "quantity": 0.0
    }
  ],
  "maintenance": [
    {
      "weekStart": "2026-12-07",
      "source": "projected",
      "quantity": 1.579,
      "machineCount": 2
    },
    {
      "weekStart": "2027-01-18",
      "source": "projected",
      "quantity": 0.79,
      "machineCount": 1
    },
    {
      "weekStart": "2027-02-08",
      "source": "projected",
      "quantity": 0.79,
      "machineCount": 1
    }
  ],
  "source": {
    "donorHub": "VLN",
    "transitHours": 14.7,
    "supplierId": null,
    "noSupplier": false,
    "moq": null,
    "packSize": null,
    "unitPriceEur": null,
    "estimatedCostEur": 28.71,
    "alternativeCostEur": 160.8,
    "savingEur": 132.09
  },
  "finalQuantity": 4.0,
  "decisionReason": "One more for the open service order",
  "decidedAt": "2026-12-10T17:01:25.496733+00:00",
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": true,
  "version": "2607"
}
```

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
  "traceId": "11fecda4d325add1dba09304a3295db6",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/forecasting/recommendations/{id}/reject`

**Typical: 200**

Request: `POST /api/v1/forecasting/recommendations/533/reject` with `If-Match: "2935"`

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
  "createdAt": "2026-12-10T17:01:59.410612+00:00",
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
  "decidedAt": "2026-12-10T17:02:00.493021+00:00",
  "transferOrderId": null,
  "purchaseOrderId": null,
  "awaitingFulfilment": false,
  "version": "2936"
}
```

**Error: 400**

Request: `POST /api/v1/forecasting/recommendations/533/reject` with `If-Match: "2935"`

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
  "traceId": "3c5df64d0002b1a4367ba8a5c9cf01c8"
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
  "traceId": "9a45fa356ae2c9c0177eb2a2214b4156",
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
  "requestedAt": "2026-12-10T16:57:34.704641+00:00",
  "startedAt": "2026-12-10T16:57:34.704641+00:00",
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
  "traceId": "4655f7e724945be139e1f8a0c1f13282",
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
  "traceId": "a78ab204523d21b1c15befad76dd0d00",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/forecasting/policy`

**Typical: 200**

Request: `PUT /api/v1/forecasting/policy` with `If-Match: "2065"`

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
  "updatedAt": "2026-12-10T16:57:35.982602+00:00",
  "version": "2077"
}
```

**Error: 409**

Request: `PUT /api/v1/forecasting/policy` with `If-Match: "2065"`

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
  "traceId": "417afbc133c7d49a296b7fa240dbbe60"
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
  "traceId": "082c2e18cc894adc443fe2d280afa81d"
}
```
