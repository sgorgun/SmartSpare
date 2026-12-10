# Examples: fleet

Real exchanges of the `fleet` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/fleet.md).

## `GET /api/v1/fleet/customers`

**Typical: 200**

Request: `GET /api/v1/fleet/customers?search=Testas%20%C5%AAkininkas%206B91C9`

Response: `200`

```json
{
  "items": [
    {
      "id": 257,
      "code": "CUST-926008",
      "name": "Testas Ūkininkas 6B91C9",
      "nameMasked": false,
      "kind": "company",
      "regionWarehouseId": 1,
      "farmSizeHa": 420.5,
      "anonymisedAt": null,
      "isArchived": false,
      "version": "2572"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/fleet/customers`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "524c5aee396d0a19d70a832aeee590da",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/csv`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/csv`

Response: `200`

```csv
﻿code,name,kind,region_warehouse_code,farm_size_ha
CUST-000001,Derlingas Laukas 1 ŽŪB,company,KNS,2098.6
CUST-000002,Agro Vilnis 2 ŽŪB,company,MRJ,128.3
CUST-000003,Petras Kazlauskas,individual,SIA,314.3
CUST-000004,Saulėtekis 4 ŽŪB,company,VLN,3001.1
CUST-000005,Aukso Varpa 5 ŽŪB,company,UTN,2537.4
CUST-000006,Antanas Kazlauskas,individual,UTN,1178.9
CUST-000007,Derlingas Laukas 7 ŽŪB,company,PNV,371.8
…
```

**Error: 401**

Request: `GET /api/v1/fleet/customers/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7e54c045570b3041142b3bddd8ed2d78",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/csv/template`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/csv/template`

Response: `200`

```csv
﻿code,name,kind,region_warehouse_code,farm_size_ha
CUST-000007,Žalioji Lanka ŽŪB,company,KLP,1250.5
```

**Error: 401**

Request: `GET /api/v1/fleet/customers/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "62074926cb51e583e11ec1687e0acc86",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/lookup?search=CUST-979533`

Response: `200`

```json
[
  {
    "id": 251,
    "code": "CUST-979533",
    "name": "CUST-979533 · T. Ū. F.",
    "detail": "individual"
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/customers/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a721c9e0ae0c2826f85ab835f2e7f932",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/1`

Response: `200` with `ETag: "988"`

```json
{
  "id": 1,
  "code": "CUST-000001",
  "name": "Derlingas Laukas 1 ŽŪB",
  "nameMasked": false,
  "kind": "company",
  "regionWarehouseId": 2,
  "farmSizeHa": 2098.6,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "988"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/customers/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6380763170adb398a68f2947e487a47e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/{id}/history`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:25.82424+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Anonymised",
          "from": null,
          "to": null
        },
        {
          "field": "Code",
          "from": null,
          "to": "CUST-000001"
        },
        {
          "field": "Farm size (ha)",
          "from": null,
          "to": "2098.6"
        }
      ],
      "reason": null
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/fleet/customers/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a6eea8f12cdcaccb211a588b2057fe0f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models`

Response: `200`

```json
{
  "items": [
    {
      "id": 13,
      "code": "CASE-MAGNUM-340",
      "name": "Magnum 340",
      "brandId": 7,
      "machineTypeId": 1,
      "isArchived": false,
      "version": "988"
    },
    {
      "id": 1,
      "code": "CL-AXI-870",
      "name": "Axion 870",
      "brandId": 1,
      "machineTypeId": 1,
      "isArchived": false,
      "version": "988"
    },
    {
      "id": 2,
      "code": "CL-LEX-7600",
      "name": "Lexion 7600",
      "brandId": 1,
      "machineTypeId": 2,
      "isArchived": false,
      "version": "988"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 16
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "fe126805c5a40755ae34bc3c791363b8",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models/csv`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models/csv`

Response: `200`

```csv
﻿code,name,brand_id,machine_type_id
CASE-MAGNUM-340,Magnum 340,7,1
CL-AXI-870,Axion 870,1,1
CL-LEX-7600,Lexion 7600,1,2
CL-LEX-8700,Lexion 8700,1,2
FE-724-VARIO,724 Vario,3,1
FE-942-VARIO,942 Vario,3,1
JD-6R-150,6R 150,2,1
…
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e24a7cb2163dfec93121c4d732b14924",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models/csv/template`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models/csv/template`

Response: `200`

```csv
﻿code,name,brand_id,machine_type_id
CL-LEX-8900,Lexion 8900,1,1
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b88543434f34ddbd501c7fab9862d055",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models/lookup`

Response: `200`

```json
[
  {
    "id": 13,
    "code": "CASE-MAGNUM-340",
    "name": "Magnum 340",
    "detail": null
  },
  {
    "id": 1,
    "code": "CL-AXI-870",
    "name": "Axion 870",
    "detail": null
  },
  {
    "id": 2,
    "code": "CL-LEX-7600",
    "name": "Lexion 7600",
    "detail": null
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3b201fd2b9fc9e3a1fc30b0460d47e82",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models/1`

Response: `200` with `ETag: "988"`

```json
{
  "id": 1,
  "code": "CL-AXI-870",
  "name": "Axion 870",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": false,
  "version": "988"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c65a241f29959aea8c7c277ae42bc6f0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-models/{id}/history`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-models/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:25.853646+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Brand",
          "from": null,
          "to": "1"
        },
        {
          "field": "Code",
          "from": null,
          "to": "CL-AXI-870"
        },
        {
          "field": "Machine type",
          "from": null,
          "to": "1"
        }
      ],
      "reason": null
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-models/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "009eedfee9976dd4a2c543d6196f3aae",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machine-types`

**Typical: 200**

Request: `GET /api/v1/fleet/machine-types`

Response: `200`

```json
[
  {
    "id": 2,
    "code": "COMBINE",
    "name": "Combine harvester"
  },
  {
    "id": 4,
    "code": "SPRAYER",
    "name": "Crop sprayer"
  },
  {
    "id": 6,
    "code": "FORAGE",
    "name": "Forage harvester"
  }
]
```

**Error: 403**

Request: `GET /api/v1/fleet/machine-types`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "718091b1fd7d63c48ce411ef0923f993",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machine-types`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "bb7bd10086d2749caa50704b4cb33a73",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines`

**Typical: 200**

Request: `GET /api/v1/fleet/machines?search=Combine%20%23801`

Response: `200`

```json
{
  "items": [
    {
      "id": 518,
      "vin": "TMD48829E24E",
      "modelName": "Axion 870",
      "brandCode": "CLAAS",
      "machineType": "TRACTOR",
      "customerCode": "CUST-000001",
      "warehouseId": 1,
      "warehouseCode": "VLN",
      "engineHours": 0.0,
      "lastReadingAt": null,
      "machineStatus": "active",
      "nextService": {
        "maintenancePlanId": 1,
        "planName": "Engine service",
        "intervalHours": 500,
        "intervalMonths": 12,
        "effectiveInterval": 500.0,
        "dueEngineHours": 500.0,
        "remainingHours": 500.0,
        "projectedDueDate": null,
        "calendarDueDate": null,
        "dueDate": null,
        "trigger": "engineHours",
        "status": "ok",
        "openOrderThreshold": null
      },
      "displayName": "Combine #801",
      "fleetLabel": "Combine #801"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/fleet/machines?pageSize=101`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "PageSize": [
      "'Page Size' must be between 1 and 100. You entered 101."
    ]
  },
  "code": "Validation",
  "traceId": "a8946b5379df7b06fa29d0d23e19334c"
}
```

**Error: 403**

Request: `GET /api/v1/fleet/machines`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "49b248ca0a1fe3ad24e16efe95ac8235",
  "code": "SS-AUTH-004"
}
```

## `GET /api/v1/fleet/machines/csv`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/csv`

Response: `200`

```csv
﻿code,model_id,customer_id,operating_condition_id,home_warehouse_id,manufacture_year,commissioned_on,status,fleet_label
010A3187C773C0391,12,34,1,1,2012,2012-04-11,active,
018E6CD517C342A24,6,165,1,3,2020,2020-04-11,active,
04009E55F53797166,7,105,1,3,2010,2010-04-11,active,
04ACB1DD5CACC8E0C,9,55,2,2,2014,2014-04-11,active,
04E40E2FFF0030D1E,1,62,1,5,2022,2022-04-11,active,
056CF2C743C195C96,11,84,1,2,2024,2024-04-11,active,
059A1FBA55022586F,14,104,3,2,2017,2017-04-11,active,
…
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6879e3e69ad4ecf5261fefc1462bb95a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/csv/template`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/csv/template`

Response: `200`

```csv
﻿code,model_id,customer_id,operating_condition_id,home_warehouse_id,manufacture_year,commissioned_on,status,fleet_label
LX901PNV2026,4,7,1,3,2025,2025-06-15,active,Combine #2
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6383d979b72034623d8d543157a66ebf",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/lookup`

Response: `200`

```json
[
  {
    "id": 1,
    "code": "010A3187C773C0391",
    "name": "Rapid A 600J (2012)",
    "detail": null
  },
  {
    "id": 2,
    "code": "018E6CD517C342A24",
    "name": "S780 (2020)",
    "detail": null
  },
  {
    "id": 3,
    "code": "04009E55F53797166",
    "name": "724 Vario (2010)",
    "detail": null
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2fdff1bb645538c0265d9c325d0d85f7",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/1`

Response: `200`

```json
{
  "machine": {
    "id": 1,
    "vin": "010A3187C773C0391",
    "modelName": "Rapid A 600J",
    "brandCode": "VAD",
    "machineType": "SEEDER",
    "customerCode": "CUST-000034",
    "warehouseId": 1,
    "warehouseCode": "VLN",
    "engineHours": 4858.8,
    "lastReadingAt": "2026-10-24T06:00:00+00:00",
    "machineStatus": "active",
    "nextService": null,
    "displayName": "Rapid A 600J (2012)",
    "fleetLabel": null
  },
  "manufactureYear": 2012,
  "commissionedOn": "2012-04-11",
  "operatingCondition": "NORMAL",
  "intervalFactor": 1.0,
  "usagePerDay": null,
  "plans": [],
  "recentReadings": [
    {
      "id": 4,
      "readAt": "2026-10-24T06:00:00+00:00",
      "hours": 4858.8,
      "source": "import",
      "recordedBy": null
    },
    {
      "id": 3,
      "readAt": "2026-07-16T06:00:00+00:00",
      "hours": 4722.7,
      "source": "import",
      "recordedBy": null
    },
    {
      "id": 2,
      "readAt": "2026-04-07T06:00:00+00:00",
      "hours": 4462.0,
      "source": "import",
      "recordedBy": null
    }
  ],
  "record": {
    "id": 1,
    "code": "010A3187C773C0391",
    "name": "Rapid A 600J (2012)",
    "fleetLabel": null,
    "modelId": 12,
    "customerId": 34,
    "operatingConditionId": 1,
    "homeWarehouseId": 1,
    "manufactureYear": 2012,
    "commissionedOn": "2012-04-11",
    "status": "active",
    "currentEngineHours": 4858.8,
    "isArchived": false,
    "version": "988"
  }
}
```

**Error: 404**

Request: `GET /api/v1/fleet/machines/999999999`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The machine does not exist.",
  "code": "Fleet.MachineNotFound",
  "traceId": "a77751ba32510d0fd3b88934d3c8fb4a"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3c0e9df6d6c9c6e3c318476515e536ab",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/{id}/history`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:25.94568+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Commissioned on",
          "from": null,
          "to": "2012-04-11"
        },
        {
          "field": "Customer",
          "from": null,
          "to": "34"
        },
        {
          "field": "Fleet label",
          "from": null,
          "to": null
        }
      ],
      "reason": null
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "9a60be1ec80f7b2403d7dced763193ca",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/{id}/readings`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/4/readings?pageSize=2`

Response: `200`

```json
{
  "items": [
    {
      "id": 9,
      "readAt": "2026-12-09T16:56:35.775916+00:00",
      "hours": 470.0,
      "source": "import",
      "recordedBy": null
    },
    {
      "id": 8,
      "readAt": "2026-10-21T16:56:35.774929+00:00",
      "hours": 370.0,
      "source": "import",
      "recordedBy": null
    }
  ],
  "page": 1,
  "pageSize": 2,
  "totalCount": 3
}
```

**Error: 404**

Request: `GET /api/v1/fleet/machines/999999999/readings`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The machine does not exist.",
  "code": "Fleet.MachineNotFound",
  "traceId": "451520800bb6ac842b53cc6b3f1faa4a"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/1/readings`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d2bc2e7520f844a9a09b1e781a4c6885",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines/{id}/service-works/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/machines/1/service-works/lookup`

Response: `200`

```json
[
  {
    "id": 29,
    "code": "EX-QYUSFM",
    "name": "Example inspection QYUSFM",
    "detail": null
  },
  {
    "id": 27,
    "code": "INSP-PRESEASON",
    "name": "Pre-season inspection",
    "detail": null
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/machines/1/service-works/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2465a78a74465d0ec1884511d5a98d33",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/maintenance-plans`

**Typical: 200**

Request: `GET /api/v1/fleet/maintenance-plans?modelId=3`

Response: `200`

```json
[
  {
    "id": 5,
    "modelId": 3,
    "modelName": "Model FL3FFC50",
    "brandCode": "JD",
    "name": "Engine FL3FFC50",
    "intervalHours": 500,
    "intervalMonths": 12,
    "kit": [
      {
        "partId": 9153360,
        "oemPartNumber": "FL3FFC50-OIL",
        "description": "Kit oil filter",
        "unitOfMeasure": "PCS",
        "quantity": 1.0
      }
    ],
    "works": [
      {
        "serviceWorkId": 3,
        "code": "PLAN-5",
        "name": "Engine FL3FFC50",
        "normHours": 1.0
      }
    ],
    "totalNormHours": 1.0
  },
  {
    "id": 6,
    "modelId": 3,
    "modelName": "Model FL3FFC50",
    "brandCode": "JD",
    "name": "Transmission FL3FFC50",
    "intervalHours": 1500,
    "intervalMonths": 24,
    "kit": [],
    "works": [],
    "totalNormHours": 0
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/maintenance-plans`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "01ab20c1cca1c7476200bf8570943fdf",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/maintenance/due`

**Typical: 200**

Request: `GET /api/v1/fleet/maintenance/due?warehouseId=29&pageSize=100`

Response: `200`

```json
{
  "items": [
    {
      "machineId": 11,
      "vin": "WHD5B28FA0000",
      "modelName": "Kit model WHD5B28FA",
      "brandCode": "JD",
      "customerCode": "CUST-577988",
      "warehouseId": 29,
      "warehouseCode": "WSMZBCS",
      "engineHours": 512.0,
      "due": {
        "maintenancePlanId": 17,
        "planName": "Engine service",
        "intervalHours": 500,
        "intervalMonths": null,
        "effectiveInterval": 500.0,
        "dueEngineHours": 500.0,
        "remainingHours": -12.0,
        "projectedDueDate": "2026-12-10",
        "calendarDueDate": null,
        "dueDate": "2026-12-10",
        "trigger": "engineHours",
        "status": "overdue",
        "openOrderThreshold": null
      },
      "hubArchived": true,
      "machineInactive": false,
      "displayName": "Kit model WHD5B28FA (2022)"
    }
  ],
  "page": 1,
  "pageSize": 100,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/fleet/maintenance/due?horizonDays=400`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "HorizonDays": [
      "'Horizon Days' must be between 0 and 365. You entered 400."
    ]
  },
  "code": "Validation",
  "traceId": "ac30800b1ea99df69a35c4a16e116f4b"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/maintenance/due`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "76f66e4783375912d5e8cc57d7afcaf6",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/operating-conditions`

**Typical: 200**

Request: `GET /api/v1/fleet/operating-conditions`

Response: `200`

```json
[
  {
    "id": 1,
    "code": "NORMAL",
    "name": "Normal operation with OEM fluids",
    "intervalFactor": 1.0
  },
  {
    "id": 2,
    "code": "HIGH_LOAD",
    "name": "Heavy draft / continuous high load",
    "intervalFactor": 0.8
  },
  {
    "id": 3,
    "code": "SEVERE_DUST",
    "name": "Severe dust (harvest, dry tillage)",
    "intervalFactor": 0.75
  }
]
```

**Error: 403**

Request: `GET /api/v1/fleet/operating-conditions`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "1d67fb37c2ec700ca1fae4fb6ee8948c",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/operating-conditions`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "444b3717c71c5c9743378eac58caaea0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-orders`

**Typical: 200**

Request: `GET /api/v1/fleet/service-orders?machineId=28`

Response: `200`

```json
{
  "items": [
    {
      "id": 26,
      "number": "SO-2026-000026",
      "machineId": 28,
      "vin": "SO9D9B04E0000",
      "modelName": "Kit model SO9D9B04E",
      "planName": "Engine service",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "status": "draft",
      "kitStatus": "reserving",
      "dueEngineHours": 500.0,
      "createdAt": "2026-12-10T16:59:06.021274+00:00",
      "completedAt": null,
      "machineDisplayName": "Kit model SO9D9B04E (2022)",
      "totalNormHours": 2.5
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/fleet/service-orders?status=parts_reserved`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Status": [
      "'Status' must be one of: draft, partsReserved, inProgress, completed, cancelled."
    ]
  },
  "code": "Validation",
  "traceId": "ff67b61287b5ac68f0374ced8d1abb5e"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/service-orders`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6a0e97114952f27e0fc1d89fffa93bff",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-orders/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/service-orders/10`

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "SO-2026-000010",
    "machineId": 11,
    "vin": "CP43471ED0000",
    "modelName": "Kit model CP43471ED",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:58:11.557243+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CP43471ED (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "96f92331-0401-4e56-bd88-de4b235e6d8b",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 20,
      "partId": 35,
      "oemPartNumber": "DW-35",
      "description": "Demand copy part",
      "unitOfMeasure": "PCS",
      "qtyRequired": 1.0,
      "qtyReserved": 0.0,
      "qtyIssued": 0.0,
      "qtyMissing": 1.0
    }
  ],
  "allowedActions": [
    "start",
    "complete",
    "cancel"
  ],
  "works": []
}
```

**Error: 404**

Request: `GET /api/v1/fleet/service-orders/999999999`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The service order does not exist.",
  "code": "Fleet.ServiceOrderNotFound",
  "traceId": "2093c601a9c511423cfc93ac82e14754"
}
```

**Error: 401**

Request: `GET /api/v1/fleet/service-orders/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d104a60cb8ee45782c93fec181091cea",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works`

Response: `200`

```json
{
  "items": [
    {
      "id": 28,
      "code": "CL-ENG-OIL",
      "name": "Engine oil and filter change (CLAAS)",
      "normHours": 1.75,
      "modelId": null,
      "brandId": 1,
      "kit": [
        {
          "partId": 202,
          "quantity": 1.0
        },
        {
          "partId": 206,
          "quantity": 18.0
        }
      ],
      "isArchived": false,
      "version": "988",
      "normHoursReview": false
    },
    {
      "id": 29,
      "code": "EX-QYUSFM",
      "name": "Example inspection QYUSFM",
      "normHours": 1.5,
      "modelId": null,
      "brandId": null,
      "kit": [],
      "isArchived": false,
      "version": "2606",
      "normHoursReview": false
    },
    {
      "id": 27,
      "code": "INSP-PRESEASON",
      "name": "Pre-season inspection",
      "normHours": 1.5,
      "modelId": null,
      "brandId": null,
      "kit": [],
      "isArchived": false,
      "version": "988",
      "normHoursReview": false
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 29
}
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ecfb46a629a63236a781317df6adcdac",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/csv`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/csv`

Response: `200`

```csv
﻿code,name,norm_hours,model_code,brand_code,kit
CL-ENG-OIL,Engine oil and filter change (CLAAS),1.75,,CLAAS,"CLAAS/0011534571*1; CLAAS/0001970050*18"
EX-QYUSFM,Example inspection QYUSFM,1.50,,,
INSP-PRESEASON,Pre-season inspection,1.50,,,
PLAN-1,Engine service,2.50,CL-AXI-870,,"CLAAS/0011534571*1; CLAAS/0011534580*1; CLAAS/0001970050*18"
PLAN-10,Transmission & hydraulic service,4.00,JD-8R-410,,"JD/RE900003*2; JD/RE900005*60"
PLAN-11,Engine service,2.50,JD-S780,,"JD/RE900001*1; JD/RE900002*1; JD/RE900004*30"
PLAN-12,Transmission & hydraulic service,4.00,JD-S780,,"JD/RE900003*2; JD/RE900005*40"
…
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a5ce71c561aa7d3503d65a321dc6bc47",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/csv/template`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/csv/template`

Response: `200`

```csv
﻿code,name,norm_hours,model_code,brand_code,kit
ENG-OIL-LX,Engine oil and filter change,2.5,CLAAS-LEXION-8700,,"CLAAS/0011534571*1; CLAAS/0001970050*30"
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2cd60853565111fc550d04eac7b7e7cf",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/lookup`

Response: `200`

```json
[
  {
    "id": 28,
    "code": "CL-ENG-OIL",
    "name": "Engine oil and filter change (CLAAS)",
    "detail": null
  },
  {
    "id": 29,
    "code": "EX-QYUSFM",
    "name": "Example inspection QYUSFM",
    "detail": null
  },
  {
    "id": 27,
    "code": "INSP-PRESEASON",
    "name": "Pre-season inspection",
    "detail": null
  }
]
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a3195be5ab6334afea621880656135e6",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/32`

Response: `200` with `ETag: "2898"`

```json
{
  "id": 32,
  "code": "PLAN-27",
  "name": "Inspection T-8F433097",
  "normHours": 1.0,
  "modelId": 3,
  "brandId": null,
  "kit": [
    {
      "partId": 202,
      "quantity": 1.0
    }
  ],
  "isArchived": false,
  "version": "2898",
  "normHoursReview": true
}
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "920f3d7c7c53faf0e920eada73d890a9",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/{id}/history`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:25.865497+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Brand",
          "from": null,
          "to": null
        },
        {
          "field": "Operation code",
          "from": null,
          "to": "PLAN-1"
        },
        {
          "field": "Model",
          "from": null,
          "to": "1"
        }
      ],
      "reason": null
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/fleet/service-works/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "39a20550106291366a97ad695599eb1d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/customers`

**Typical: 201**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-939646",
  "name": "Example Farm QYUSFM UAB",
  "kind": "company",
  "regionWarehouseId": 5,
  "farmSizeHa": 120
}
```

Response: `201` with `Location: /api/v1/fleet/customers/261`, `ETag: "2590"`

```json
{
  "id": 261,
  "code": "CUST-939646",
  "name": "Example Farm QYUSFM UAB",
  "nameMasked": false,
  "kind": "company",
  "regionWarehouseId": 5,
  "farmSizeHa": 120.0,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "2590"
}
```

**Error: 422**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-915702",
  "name": "Testas Ūkininkas C5CD56",
  "kind": "individual",
  "regionWarehouseId": 32001,
  "farmSizeHa": 420.5
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The regional hub TARC is archived and cannot be chosen",
  "code": "SS500",
  "traceId": "e6995163a41d3f86baca2fd517e43d94"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-979533",
  "name": "Testas Ūkininkas F37EAB",
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "d67fbebbf9180936022d89a1fcecd3dc",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/customers/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/csv`

```text
--caeffe85-d85f-4030-a313-c00e978cb161
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=customers.csv; filename*=utf-8''customers.csv

code,name,kind,region_warehouse_code,farm_size_ha
CUST-925169,Testas Ūkininkas 991263,individual,VLN,12.5

--caeffe85-d85f-4030-a313-c00e978cb161--
```

Response: `200`

```json
{
  "dryRun": false,
  "applied": true,
  "rows": 1,
  "created": 1,
  "updated": 0,
  "unchanged": 0,
  "errors": []
}
```

**Error: 403**

Request: `POST /api/v1/fleet/customers/csv`

```text
--a7c35d34-303d-4c1e-8222-841ea3b7d8a7
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=customers.csv; filename*=utf-8''customers.csv

code,name,kind,region_warehouse_code,farm_size_ha
CUST-932455,J. P.,individual,KLP,

--a7c35d34-303d-4c1e-8222-841ea3b7d8a7--
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "The record holds personal data that you see masked; writing it needs the permission to see personal data.",
  "code": "Catalog.PersonalDataRequired",
  "traceId": "dc6377a0a41bc4755ae9710d15425bfc"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/customers/csv`

```text
--2b434956-a5e5-4d2d-9683-99cb30bd527c
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--2b434956-a5e5-4d2d-9683-99cb30bd527c--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6330de2bf04fd39f3fc8b177d0bd9487",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/customers/{id}/anonymise`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/254/anonymise`

Response: `200`

```json
{
  "id": 254,
  "code": "CUST-932350",
  "name": "Anonymised Customer",
  "nameMasked": false,
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5,
  "anonymisedAt": "2026-12-10T17:01:11.737375+00:00",
  "isArchived": false,
  "version": "2561"
}
```

**Error: 422**

Request: `POST /api/v1/fleet/customers/258/anonymise`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Only a private farmer's personal data is anonymised; a company's name is not personal data.",
  "code": "Fleet.CustomerNotIndividual",
  "traceId": "9dc082d986e10bad3b8bf8d7a58a4ff5"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/customers/254/anonymise`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "21c943a86754d4dd3295a9adebf63602",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/customers/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/261/archive` with `If-Match: "2590"`

Response: `200`

```json
{
  "id": 261,
  "code": "CUST-939646",
  "name": "Example Farm QYUSFM UAB",
  "nameMasked": false,
  "kind": "company",
  "regionWarehouseId": 5,
  "farmSizeHa": 120.0,
  "anonymisedAt": null,
  "isArchived": true,
  "version": "2592"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/customers/260/archive` with `If-Match: "2586"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "1 machine(s) in service"
  ],
  "traceId": "2619b10a007ba039de2420459ed19803"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/customers/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "afe1b4d822794f63664ee8dc4f5e4597",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/customers/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/261/restore` with `If-Match: "2592"`

Response: `200`

```json
{
  "id": 261,
  "code": "CUST-939646",
  "name": "Example Farm QYUSFM UAB",
  "nameMasked": false,
  "kind": "company",
  "regionWarehouseId": 5,
  "farmSizeHa": 120.0,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "2594"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/customers/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b1656adfcac877921b0f20bfd8ea3933",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models`

**Typical: 201**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-0D120811",
  "name": "Model T-0D120811",
  "brandId": 1,
  "machineTypeId": 1
}
```

Response: `201` with `Location: /api/v1/fleet/machine-models/17`, `ETag: "2882"`

```json
{
  "id": 17,
  "code": "T-0D120811",
  "name": "Model T-0D120811",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": false,
  "version": "2882"
}
```

**Error: 422**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-826FB2AB",
  "name": "Model T-826FB2AB",
  "brandId": 32002,
  "machineTypeId": 1
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The brand TARCB is archived and cannot be chosen",
  "code": "SS500",
  "traceId": "f38b4826f118969de5613bbba8f6d46d"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-0B2C0398",
  "name": "Model T-0B2C0398",
  "brandId": 1,
  "machineTypeId": 1
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "af1a0253e4e9fc1818d02f09f9fdfd1f",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/machine-models/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/machine-models/csv?dryRun=true`

```text
--2b37ac5d-5578-46c7-bbd8-45e8f1c93c45
Content-Disposition: form-data; name=file; filename=export.csv; filename*=utf-8''export.csv

﻿code,name,brand_id,machine_type_id
CASE-MAGNUM-340,Magnum 340,7,1
CL-AXI-870,Axion 870,1,1
CL-LEX-7600,Lexion 7600,1,2
CL-LEX-8700,Lexion 8700,1,2
…
```

Response: `200`

```json
{
  "dryRun": true,
  "applied": false,
  "rows": 15,
  "created": 0,
  "updated": 0,
  "unchanged": 15,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machine-models/csv`

```text
--aa4ffd69-cdcf-48de-970f-90838c87549e
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--aa4ffd69-cdcf-48de-970f-90838c87549e--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2eb263511a31139418217358e7839669",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/machine-models/18/archive` with `If-Match: "2945"`

Response: `200`

```json
{
  "id": 18,
  "code": "T-0B2C0398",
  "name": "Renamed T-0B2C0398",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": true,
  "version": "2947"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machine-models/12/archive` with `If-Match: "988"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "30 machine(s) in use"
  ],
  "traceId": "e9740dfca9fda4b7311442f4df4eb145"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machine-models/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "5dde6ab09eb371a5cecd27506105ea3e",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/fleet/machine-models/16/restore` with `If-Match: "2598"`

Response: `200`

```json
{
  "id": 16,
  "code": "EX-QYUSFM",
  "name": "Example model QYUSFM",
  "brandId": 1,
  "machineTypeId": 2,
  "isArchived": false,
  "version": "2600"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machine-models/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1ef100cec9e45eab7aea049beb375756",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines`

**Typical: 201**

Request: `POST /api/v1/fleet/machines`

```json
{
  "code": "TMD48829E24E",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "fleetLabel": "Combine #801"
}
```

Response: `201` with `Location: /api/v1/fleet/machines/518`, `ETag: "2468"`

```json
{
  "id": 518,
  "code": "TMD48829E24E",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #801",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2468"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machines`

```json
{
  "code": "TMD48829E24Z",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "fleetLabel": "Combine #801"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A record with the same value already exists (uq_machine_customer_fleet_label).",
  "code": "Database.UniqueViolation",
  "traceId": "05cd7d34637d6517f49fcef0344391dd"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machines`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "744d204ed6c791902e9c5136bfb08f71",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/machines/csv?dryRun=true`

```text
--c9b38baf-b0f1-46ac-bc61-ae87becd2f82
Content-Disposition: form-data; name=file; filename=export.csv; filename*=utf-8''export.csv

﻿code,model_id,customer_id,operating_condition_id,home_warehouse_id,manufacture_year,commissioned_on,status,fleet_label
010A3187C773C0391,12,34,1,1,2012,2012-04-11,active,
018E6CD517C342A24,6,165,1,3,2020,2020-04-11,active,
04009E55F53797166,7,105,1,3,2010,2010-04-11,active,
04ACB1DD5CACC8E0C,9,55,2,2,2014,2014-04-11,active,
…
```

Response: `200`

```json
{
  "dryRun": true,
  "applied": false,
  "rows": 517,
  "created": 0,
  "updated": 0,
  "unchanged": 517,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machines/csv`

```text
--b66f5bc5-b6fb-4a46-aacd-2c981cf7c68a
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--b66f5bc5-b6fb-4a46-aacd-2c981cf7c68a--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d8a055fde8267b531cac1656bd22c6a9",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/machines/520/archive` with `If-Match: "2476"`

Response: `200`

```json
{
  "id": 520,
  "code": "TM192DC6BB96",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #178",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "decommissioned",
  "currentEngineHours": 0.0,
  "isArchived": true,
  "version": "2479"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machines/501/archive` with `If-Match: "988"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "2 open service order(s)"
  ],
  "traceId": "eba8974c6ed88d95ed09874f068df59e"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machines/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a5883917d8f11a9a9f272c0fe7196048",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/{id}/readings`

**Typical: 201**

Request: `POST /api/v1/fleet/machines/521/readings`

```json
{
  "hours": 0,
  "readAt": "2026-09-01T17:01:00.4360129+00:00",
  "source": null
}
```

Response: `201` with `Location: /api/v1/fleet/machines/521/readings`

```json
{
  "reading": {
    "id": 2115,
    "readAt": "2026-09-01T17:01:00.436012+00:00",
    "hours": 0.0,
    "source": "manual",
    "recordedBy": "8f635e71-ed85-4fc7-9bf8-d1aad9837d65"
  },
  "engineHours": 0.0,
  "replayed": false,
  "draftedOrders": [],
  "warnings": []
}
```

**Error: 422**

Request: `POST /api/v1/fleet/machines/8/readings`

```json
{
  "hours": 445,
  "readAt": "2026-12-10T17:26:35.071651+00:00",
  "source": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The reading time cannot be in the future.",
  "code": "SS104",
  "traceId": "90c668faa04f6d0c8b55d0e4d8d4aeb2"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machines/11/readings`

```json
{
  "hours": 451,
  "readAt": "2026-12-10T14:56:37.8446613+00:00",
  "source": null
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A reading with a different value already exists for this machine at this time.",
  "code": "Fleet.ReadingConflict",
  "traceId": "e9361ede70011a66910e1ccb0babcf64"
}
```

## `POST /api/v1/fleet/machines/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/fleet/machines/520/restore` with `If-Match: "2479"`

Response: `200`

```json
{
  "id": 520,
  "code": "TM192DC6BB96",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #178",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2483"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/machines/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "0948fb1a7c6e72092b0eb508cbb4c36a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/service-orders`

**Typical: 201**

Request: `POST /api/v1/fleet/service-orders`

```json
{
  "machineId": 24,
  "maintenancePlanId": null,
  "lines": [
    {
      "partId": 9113258,
      "quantity": 1
    }
  ],
  "serviceWorkIds": null
}
```

Response: `201` with `Location: /api/v1/fleet/service-orders/22`

```json
{
  "order": {
    "id": 22,
    "number": "SO-2026-000022",
    "machineId": 24,
    "vin": "SO48FC9AF0000",
    "modelName": "Model SO48FC9A",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:59:02.031615+00:00",
    "completedAt": null,
    "machineDisplayName": "Model SO48FC9A (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "d118278e-39db-433c-abf7-d1c5b7d60ab2",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 39,
      "partId": 9113258,
      "oemPartNumber": "SO48FC9A-OIL",
      "description": "Kit oil filter",
      "unitOfMeasure": "PCS",
      "qtyRequired": 1.0,
      "qtyReserved": 0.0,
      "qtyIssued": 0.0,
      "qtyMissing": 1.0
    }
  ],
  "allowedActions": [
    "cancel",
    "editLines"
  ],
  "works": []
}
```

**Error: 422**

Request: `POST /api/v1/fleet/service-orders`

```json
{
  "machineId": 20,
  "maintenancePlanId": null,
  "lines": null,
  "serviceWorkIds": [
    25
  ]
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The service work SOE9E991-X is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "f94331bd38aa442a39b525eaefb188ef"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/service-orders`

```json
{
  "machineId": 19,
  "maintenancePlanId": 20,
  "lines": null,
  "serviceWorkIds": null
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The plan already has an open service order for this machine.",
  "code": "Fleet.ServiceOrderExists",
  "traceId": "8c8c1306f7e2a932526e30a4f992903b"
}
```

## `POST /api/v1/fleet/service-orders/{id}/cancel`

**Typical: 200**

Request: `POST /api/v1/fleet/service-orders/17/cancel`

```json
{
  "reason": "Duplicate"
}
```

Response: `200`

```json
{
  "order": {
    "id": 17,
    "number": "SO-2026-000017",
    "machineId": 17,
    "vin": "CN6B70E2D0000",
    "modelName": "Kit model CN6B70E2D",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "cancelled",
    "kitStatus": "released",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:58:42.53951+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CN6B70E2D (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": "Duplicate",
  "createdBy": "6429c3e0-613b-46ee-afdf-f0441df4a559",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 33,
      "partId": 49,
      "oemPartNumber": "CN6B70E2-REP",
      "description": "Repair part",
      "unitOfMeasure": "PCS",
      "qtyRequired": 1.0,
      "qtyReserved": 0.0,
      "qtyIssued": 0.0,
      "qtyMissing": 1.0
    }
  ],
  "allowedActions": [],
  "works": []
}
```

**Error: 409**

Request: `POST /api/v1/fleet/service-orders/17/cancel`

```json
{
  "reason": "Again"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A service order that is cancelled cannot be cancelled.",
  "code": "SS300",
  "traceId": "0e60f89b4094e6cf6eaf4304df2144d3"
}
```

**Error: 400**

Request: `POST /api/v1/fleet/service-orders/17/cancel`

```json
{
  "reason": " "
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
      "A cancellation needs a reason."
    ]
  },
  "code": "Validation",
  "traceId": "c086139f9f0a10c2a9d9b3277d8020aa"
}
```

## `POST /api/v1/fleet/service-orders/{id}/complete`

**Typical: 200**

Request: `POST /api/v1/fleet/service-orders/10/complete`

```json
{
  "engineHours": 515
}
```

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "SO-2026-000010",
    "machineId": 11,
    "vin": "CP43471ED0000",
    "modelName": "Kit model CP43471ED",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "completed",
    "kitStatus": "issued",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:58:11.557243+00:00",
    "completedAt": "2026-12-10T16:58:13.708271+00:00",
    "machineDisplayName": "Kit model CP43471ED (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": 515.0,
  "cancelReason": null,
  "createdBy": "96f92331-0401-4e56-bd88-de4b235e6d8b",
  "kitReservedAt": "2026-12-10T16:58:13.529741+00:00",
  "lines": [
    {
      "id": 20,
      "partId": 35,
      "oemPartNumber": "DW-35",
      "description": "Demand copy part",
      "unitOfMeasure": "PCS",
      "qtyRequired": 1.0,
      "qtyReserved": 1.0,
      "qtyIssued": 0.0,
      "qtyMissing": 0
    }
  ],
  "allowedActions": [],
  "works": []
}
```

**Error: 409**

Request: `POST /api/v1/fleet/service-orders/11/complete`

```json
{
  "engineHours": 441
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A service order that is completed cannot be completed.",
  "code": "SS300",
  "traceId": "8dddbfe8b273dc42fc702c55639e3bcd"
}
```

**Error: 404**

Request: `POST /api/v1/fleet/service-orders/999999999/complete`

```json
{
  "engineHours": 440
}
```

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The service order does not exist.",
  "code": "Fleet.ServiceOrderNotFound",
  "traceId": "56fa00d236aec7602c9a6ca56da9d928"
}
```

## `POST /api/v1/fleet/service-orders/{id}/start`

**Typical: 200**

Request: `POST /api/v1/fleet/service-orders/10/start`

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "SO-2026-000010",
    "machineId": 11,
    "vin": "CP43471ED0000",
    "modelName": "Kit model CP43471ED",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "inProgress",
    "kitStatus": "reserved",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:58:11.557243+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CP43471ED (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "96f92331-0401-4e56-bd88-de4b235e6d8b",
  "kitReservedAt": "2026-12-10T16:58:13.529741+00:00",
  "lines": [
    {
      "id": 20,
      "partId": 35,
      "oemPartNumber": "DW-35",
      "description": "Demand copy part",
      "unitOfMeasure": "PCS",
      "qtyRequired": 1.0,
      "qtyReserved": 1.0,
      "qtyIssued": 0.0,
      "qtyMissing": 0
    }
  ],
  "allowedActions": [
    "complete",
    "cancel"
  ],
  "works": []
}
```

**Error: 409**

Request: `POST /api/v1/fleet/service-orders/25/start`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A service order that is cancelled cannot be started.",
  "code": "SS300",
  "traceId": "8524bc6c2833d7dfe805e6adb1a6deb6"
}
```

**Error: 404**

Request: `POST /api/v1/fleet/service-orders/999999999/start`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The service order does not exist.",
  "code": "Fleet.ServiceOrderNotFound",
  "traceId": "dea74377bc07a727684b99a7741597c0"
}
```

## `POST /api/v1/fleet/service-works`

**Typical: 201**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "EX-QYUSFM",
  "name": "Example inspection QYUSFM",
  "normHours": 1.5,
  "modelId": null,
  "brandId": null,
  "kit": []
}
```

Response: `201` with `Location: /api/v1/fleet/service-works/29`, `ETag: "2602"`

```json
{
  "id": 29,
  "code": "EX-QYUSFM",
  "name": "Example inspection QYUSFM",
  "normHours": 1.5,
  "modelId": null,
  "brandId": null,
  "kit": [],
  "isArchived": false,
  "version": "2602",
  "normHoursReview": false
}
```

**Error: 422**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "T-68C73C0B",
  "name": "Work T-68C73C0B",
  "normHours": 1.75,
  "modelId": null,
  "brandId": null,
  "kit": [
    {
      "partId": 999032003,
      "quantity": 1
    }
  ]
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The part T-INACTIVE is not active and cannot join a standard kit",
  "code": "SS500",
  "traceId": "92ff9898ff06094a80a37c0c02b18d44"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "T-4545EC5EK",
  "name": "Work T-4545EC5E",
  "normHours": 1.75,
  "modelId": null,
  "brandId": null,
  "kit": [
    {
      "partId": 202,
      "quantity": 1
    },
    {
      "partId": 206,
      "quantity": 18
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
  "traceId": "37bd7c2a8a66552c63e1ba6ec61f7800",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/service-works/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/service-works/csv?dryRun=true`

```text
--3d6746a4-0746-430c-87ba-996aee09f5cd
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=service-works.csv; filename*=utf-8''service-works.csv

code,name,norm_hours,model_code,brand_code,kit
T-C66FCE3D,Imported work,1.5,,CLAAS,CLAAS/0011534571*1; CLAAS/0001970050*18
T-C66FCE3DX,Broken work,1.5,,NOPE,CLAAS/UNKNOWN*1

…
```

Response: `200`

```json
{
  "dryRun": true,
  "applied": false,
  "rows": 2,
  "created": 1,
  "updated": 0,
  "unchanged": 0,
  "errors": [
    {
      "line": 3,
      "column": "brand_code",
      "code": "UNKNOWN_REF",
      "message": "Unknown brand code NOPE."
    },
    {
      "line": 3,
      "column": "kit",
      "code": "UNKNOWN_REF",
      "message": "The part CLAAS/UNKNOWN is not in the catalogue."
    }
  ]
}
```

**Error: 401**

Request: `POST /api/v1/fleet/service-works/csv`

```text
--b4382774-8aa5-4430-9ebf-042d1cd81d71
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--b4382774-8aa5-4430-9ebf-042d1cd81d71--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7edba8fc8ebf9554f156eda74356a408",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/service-works/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/service-works/29/archive` with `If-Match: "2602"`

Response: `200`

```json
{
  "id": 29,
  "code": "EX-QYUSFM",
  "name": "Example inspection QYUSFM",
  "normHours": 1.5,
  "modelId": null,
  "brandId": null,
  "kit": [],
  "isArchived": true,
  "version": "2604",
  "normHoursReview": false
}
```

**Error: 401**

Request: `POST /api/v1/fleet/service-works/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d036a3e2e64994e9290c1185ac4f834c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/service-works/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/fleet/service-works/29/restore` with `If-Match: "2604"`

Response: `200`

```json
{
  "id": 29,
  "code": "EX-QYUSFM",
  "name": "Example inspection QYUSFM",
  "normHours": 1.5,
  "modelId": null,
  "brandId": null,
  "kit": [],
  "isArchived": false,
  "version": "2606",
  "normHoursReview": false
}
```

**Error: 401**

Request: `POST /api/v1/fleet/service-works/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1c593a5b331932b908bb0b2510ec07c9",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/fleet/customers/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/customers/254` with `If-Match: "2558"`

```json
{
  "code": "CUST-932350",
  "name": "Testas Ūkininkas 233C60",
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5
}
```

Response: `200`

```json
{
  "id": 254,
  "code": "CUST-932350",
  "name": "Testas Ūkininkas 233C60",
  "nameMasked": false,
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "2560"
}
```

**Error: 422**

Request: `PUT /api/v1/fleet/customers/254` with `If-Match: "2561"`

```json
{
  "code": "CUST-932350",
  "name": "Testas Ūkininkas 233C60",
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The customer was anonymised and cannot be changed.",
  "code": "Fleet.CustomerAnonymised",
  "traceId": "6c630e36ba6c0a825c5dc1905a073490"
}
```

**Error: 403**

Request: `PUT /api/v1/fleet/customers/253` with `If-Match: "2552"`

```json
{
  "code": "CUST-932455",
  "name": "Testas Ūkininkas 64EA1D",
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "The record holds personal data that you see masked; writing it needs the permission to see personal data.",
  "code": "Catalog.PersonalDataRequired",
  "traceId": "d20744b9b1f6a18b993fbdc0dc7a97fc"
}
```

## `PUT /api/v1/fleet/machine-models/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/machine-models/18` with `If-Match: "2943"`

```json
{
  "code": "T-0B2C0398",
  "name": "Renamed T-0B2C0398",
  "brandId": 1,
  "machineTypeId": 1
}
```

Response: `200`

```json
{
  "id": 18,
  "code": "T-0B2C0398",
  "name": "Renamed T-0B2C0398",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": false,
  "version": "2945"
}
```

**Error: 401**

Request: `PUT /api/v1/fleet/machine-models/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "732969f408184d8c1b0b752d7173133b",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/fleet/machines/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/machines/521` with `If-Match: "2491"`

```json
{
  "code": "TME4702BFFB0",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "inactive",
  "fleetLabel": "Combine #900"
}
```

Response: `200`

```json
{
  "id": 521,
  "code": "TME4702BFFB0",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #900",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "inactive",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2494"
}
```

**Error: 422**

Request: `PUT /api/v1/fleet/machines/518` with `If-Match: "2468"`

```json
{
  "code": "OTHERVIN123",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "fleetLabel": "Combine #801"
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The code never changes after creation, for administrators too, because files, the demo data and reports refer to it.",
  "code": "Catalog.CodeImmutable",
  "traceId": "aede8dee89a7556cc5a013dbabcee8dc"
}
```

**Error: 401**

Request: `PUT /api/v1/fleet/machines/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "47d8e283447054302b1479f1ab91f17a",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/fleet/service-orders/{id}/lines`

**Typical: 200**

Request: `PUT /api/v1/fleet/service-orders/3/lines`

```json
{
  "lines": [
    {
      "partId": 6,
      "quantity": 20
    },
    {
      "partId": 8,
      "quantity": 2
    }
  ]
}
```

Response: `200`

```json
{
  "order": {
    "id": 3,
    "number": "SO-2026-000003",
    "machineId": 3,
    "vin": "KEDB1BD6A0000",
    "modelName": "Kit model KEDB1BD6A",
    "planName": "Engine service",
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": 500.0,
    "createdAt": "2026-12-10T16:56:43.134714+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model KEDB1BD6A (2022)",
    "totalNormHours": 2.5
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "9aabeedd-b4bb-40d7-8589-9d8126c37685",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 6,
      "partId": 6,
      "oemPartNumber": null,
      "description": null,
      "unitOfMeasure": null,
      "qtyRequired": 20.0,
      "qtyReserved": 0.0,
      "qtyIssued": 0.0,
      "qtyMissing": 20.0
    },
    {
      "id": 7,
      "partId": 8,
      "oemPartNumber": "KEDB1BD6-EXTRA",
      "description": "Kit edit part",
      "unitOfMeasure": "PCS",
      "qtyRequired": 2.0,
      "qtyReserved": 0.0,
      "qtyIssued": 0.0,
      "qtyMissing": 2.0
    }
  ],
  "allowedActions": [
    "start",
    "complete",
    "cancel"
  ],
  "works": [
    {
      "serviceWorkId": 3,
      "code": "PLAN-3",
      "name": "Engine service",
      "normHours": 2.5
    }
  ]
}
```

**Error: 422**

Request: `PUT /api/v1/fleet/service-orders/4/lines`

```json
{
  "lines": [
    {
      "partId": 9183741,
      "quantity": 1
    },
    {
      "partId": 9207330,
      "quantity": 1
    }
  ]
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The part AR2BD98D-K-OFF is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "e197685ddd42fb3daefea3af67b7faa5"
}
```

**Error: 409**

Request: `PUT /api/v1/fleet/service-orders/2/lines`

```json
{
  "lines": [
    {
      "partId": 4,
      "quantity": 10
    }
  ]
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A service order that is in progress cannot be changed.",
  "code": "SS300",
  "traceId": "feb4664a2094bb730b5395f47b56d576"
}
```

## `PUT /api/v1/fleet/service-works/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/service-works/32` with `If-Match: "2898"`

```json
{
  "code": "PLAN-27",
  "name": "Inspection T-8F433097",
  "normHours": 1.0,
  "modelId": 3,
  "brandId": null,
  "kit": [
    {
      "partId": 202,
      "quantity": 1.0
    }
  ]
}
```

Response: `200`

```json
{
  "id": 32,
  "code": "PLAN-27",
  "name": "Inspection T-8F433097",
  "normHours": 1.0,
  "modelId": 3,
  "brandId": null,
  "kit": [
    {
      "partId": 202,
      "quantity": 1.0
    }
  ],
  "isArchived": false,
  "version": "2900",
  "normHoursReview": false
}
```

**Error: 401**

Request: `PUT /api/v1/fleet/service-works/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a4bb313cfd26a8aa3ad82e3e5744e6b9",
  "code": "SS-AUTH-003"
}
```
