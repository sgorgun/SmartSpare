# Examples: fleet

Real exchanges of the `fleet` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/fleet.md).

## `GET /api/v1/fleet/customers`

**Typical: 200**

Request: `GET /api/v1/fleet/customers?search=Testas%20%C5%AAkininkas%20340E12`

Response: `200`

```json
{
  "items": [
    {
      "id": 257,
      "code": "CUST-950570",
      "name": "Testas Ūkininkas 340E12",
      "nameMasked": false,
      "kind": "company",
      "regionWarehouseId": 1,
      "farmSizeHa": 420.5,
      "anonymisedAt": null,
      "isArchived": false,
      "version": "2571"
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
  "traceId": "e88cd33c9e4f75fb494e7c2c259f2ea1",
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
  "traceId": "cc018ee9ac1355ef9bfe2992e39f5baf",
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
  "traceId": "5df74f53657a93027eae6384279d872b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/customers/lookup`

**Typical: 200**

Request: `GET /api/v1/fleet/customers/lookup?search=CUST-947265`

Response: `200`

```json
[
  {
    "id": 251,
    "code": "CUST-947265",
    "name": "CUST-947265 · T. Ū. 7.",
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
  "traceId": "c8e681489d5cd609c98e690ab009ff66",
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
  "traceId": "f57798baad0c80eff5c5e01622ece638",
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
      "at": "2026-12-10T16:07:40.318528+00:00",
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
  "traceId": "c00ab623830854bd481f100dc80b14cc",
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
  "totalCount": 15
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
  "traceId": "23debad91243db6f01f0c49eb3aed449",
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
  "traceId": "239147c0264267281440a4df8f49ace8",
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
  "traceId": "d5f4c90c201dce3333e7d6ce0ce6d53c",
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
  "traceId": "29854e4d4a453849cab88cc064e6c9db",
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
  "traceId": "f83b0432ba3a7b4caf554dd264f3078f",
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
      "at": "2026-12-10T16:07:40.339902+00:00",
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
  "traceId": "b0fb71d9962f5061e69d75b45811ab24",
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
  "traceId": "403abfa79cfe4c0c8d4568f327735e4b",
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
  "traceId": "5d6a3663e4ee154e85e7de163a969a2e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/machines`

**Typical: 200**

Request: `GET /api/v1/fleet/machines?search=Combine%20%23726`

Response: `200`

```json
{
  "items": [
    {
      "id": 518,
      "vin": "TMCE48A3FAE5",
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
      "displayName": "Combine #726",
      "fleetLabel": "Combine #726"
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
  "traceId": "89ebb054052b36578483d40d2d2c3af6"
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
  "traceId": "b87bb66f0b305de32c08c89335238e35",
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
  "traceId": "53b847b24f84b1f040c42eb2fbe5f62c",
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
  "traceId": "c5c2d7c381a9b8b1ef7244c1ae42e45e",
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
  "traceId": "216b6af00db65a99ac06d2999c275c68",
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
  "traceId": "2acdc14aff0a8558b15b456a6d6f6563"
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
  "traceId": "7bb978497d2a4a2cb330dc56508545ef",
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
      "at": "2026-12-10T16:07:40.41079+00:00",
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
  "traceId": "9c6a464e52b1556577d65b61f6e085c2",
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
      "readAt": "2026-12-09T16:07:15.404539+00:00",
      "hours": 470.0,
      "source": "import",
      "recordedBy": null
    },
    {
      "id": 8,
      "readAt": "2026-10-21T16:07:15.403755+00:00",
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
  "traceId": "9101026f0f642a868df3b82e4b3a1060"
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
  "traceId": "f55968459aac87316a6d6031e132acd8",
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
  "traceId": "5060c1804cb99c55e2f2171f5ddf224c",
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
    "modelName": "Model FLEFBEAA",
    "brandCode": "JD",
    "name": "Engine FLEFBEAA",
    "intervalHours": 500,
    "intervalMonths": 12,
    "kit": [
      {
        "partId": 9151914,
        "oemPartNumber": "FLEFBEAA-OIL",
        "description": "Kit oil filter",
        "unitOfMeasure": "PCS",
        "quantity": 1.0
      }
    ],
    "works": [
      {
        "serviceWorkId": 3,
        "code": "PLAN-5",
        "name": "Engine FLEFBEAA",
        "normHours": 1.0
      }
    ],
    "totalNormHours": 1.0
  },
  {
    "id": 6,
    "modelId": 3,
    "modelName": "Model FLEFBEAA",
    "brandCode": "JD",
    "name": "Transmission FLEFBEAA",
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
  "traceId": "3e8451f491229a78b4c957999b59c402",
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
      "vin": "WH33F932A0000",
      "modelName": "Kit model WH33F932A",
      "brandCode": "JD",
      "customerCode": "CUST-453329",
      "warehouseId": 29,
      "warehouseCode": "WUTJILK",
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
      "displayName": "Kit model WH33F932A (2022)"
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
  "traceId": "dcd6a9c1e5467a18eb1fb0532e3b7211"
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
  "traceId": "38f4422d811b957e40e76716090bb4c3",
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
  "traceId": "54b5258c0afc4a53034e06e86a8353e7",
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
  "traceId": "9e98520aa7df571a9c45a75d4ddc4a7f",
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
      "vin": "SO8A1D1BE0000",
      "modelName": "Kit model SO8A1D1BE",
      "planName": "Engine service",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "status": "draft",
      "kitStatus": "reserving",
      "dueEngineHours": 500.0,
      "createdAt": "2026-12-10T16:09:35.40871+00:00",
      "completedAt": null,
      "machineDisplayName": "Kit model SO8A1D1BE (2022)",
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
  "traceId": "1ecf53a4f1a815eb4b16e30fd7a27b83"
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
  "traceId": "6a85f95153329b6fbd2f874b8a74a039",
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
    "vin": "CP14A6BBD0000",
    "modelName": "Kit model CP14A6BBD",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:08:37.486096+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CP14A6BBD (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "35fa57d9-3894-4f37-8620-a016213cddc5",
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
  "traceId": "2e64b8bdce905ae0c560b77e6ac12205"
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
  "traceId": "7b3f5134fb346d829afa3e02f405a79b",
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
    },
    {
      "id": 1,
      "code": "PLAN-1",
      "name": "Engine service",
      "normHours": 2.5,
      "modelId": 1,
      "brandId": null,
      "kit": [
        {
          "partId": 202,
          "quantity": 1.0
        },
        {
          "partId": 203,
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
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 28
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
  "traceId": "9741607e9aa190d3404a7a045dcdf468",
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
INSP-PRESEASON,Pre-season inspection,1.50,,,
PLAN-1,Engine service,2.50,CL-AXI-870,,"CLAAS/0011534571*1; CLAAS/0011534580*1; CLAAS/0001970050*18"
PLAN-10,Transmission & hydraulic service,4.00,JD-8R-410,,"JD/RE900003*2; JD/RE900005*60"
PLAN-11,Engine service,2.50,JD-S780,,"JD/RE900001*1; JD/RE900002*1; JD/RE900004*30"
PLAN-12,Transmission & hydraulic service,4.00,JD-S780,,"JD/RE900003*2; JD/RE900005*40"
PLAN-13,Engine service,2.50,FE-724-VARIO,,"FENDT/F900001.010*1; FENDT/F900002.010*1; FENDT/F900004.010*18"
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
  "traceId": "6925bcace1253fca58970a75b2820485",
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
  "traceId": "6f39d4ff961c133c062a51a2d8ae31ef",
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
    "id": 27,
    "code": "INSP-PRESEASON",
    "name": "Pre-season inspection",
    "detail": null
  },
  {
    "id": 1,
    "code": "PLAN-1",
    "name": "Engine service",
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
  "traceId": "b8da14cbf3e26b288e43ea84815dabf5",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/fleet/service-works/{id}`

**Typical: 200**

Request: `GET /api/v1/fleet/service-works/31`

Response: `200` with `ETag: "2813"`

```json
{
  "id": 31,
  "code": "PLAN-27",
  "name": "Inspection T-93F61D05",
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
  "version": "2813",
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
  "traceId": "a6d2986a3e31d5b675b6bf525206a77f",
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
      "at": "2026-12-10T16:07:40.348828+00:00",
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
  "traceId": "dbd9af2f949552e4458707016d61445c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/customers`

**Typical: 201**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-950570",
  "name": "Testas Ūkininkas 340E12",
  "kind": "company",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5
}
```

Response: `201` with `Location: /api/v1/fleet/customers/257`, `ETag: "2571"`

```json
{
  "id": 257,
  "code": "CUST-950570",
  "name": "Testas Ūkininkas 340E12",
  "nameMasked": false,
  "kind": "company",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "2571"
}
```

**Error: 422**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-970357",
  "name": "Testas Ūkininkas ECDE77",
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
  "traceId": "474dd3ef145d2f2d49f38e3716cbc83f"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/customers`

```json
{
  "code": "CUST-947265",
  "name": "Testas Ūkininkas 7DC592",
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
  "traceId": "f5cf2d43142bd539ed41ac46a15e38ed",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/customers/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/csv`

```text
--ebc9e802-5ca5-46c9-9419-a7975d3fea4d
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=customers.csv; filename*=utf-8''customers.csv

code,name,kind,region_warehouse_code,farm_size_ha
CUST-926572,Testas Ūkininkas F16CC3,individual,VLN,12.5

--ebc9e802-5ca5-46c9-9419-a7975d3fea4d--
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
--977b74d3-8200-4ebd-ada5-57ff89cd794f
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=customers.csv; filename*=utf-8''customers.csv

code,name,kind,region_warehouse_code,farm_size_ha
CUST-995291,J. P.,individual,KLP,

--977b74d3-8200-4ebd-ada5-57ff89cd794f--
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "The record holds personal data that you see masked; writing it needs the permission to see personal data.",
  "code": "Catalog.PersonalDataRequired",
  "traceId": "0d3781fe948f44afebe8d0c0760e693e"
}
```

**Error: 401**

Request: `POST /api/v1/fleet/customers/csv`

```text
--0d253112-28b5-491f-bd56-1089ac06beab
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--0d253112-28b5-491f-bd56-1089ac06beab--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ff1b2ae269e26cda591845edda91ede1",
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
  "code": "CUST-905975",
  "name": "Anonymised Customer",
  "nameMasked": false,
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5,
  "anonymisedAt": "2026-12-10T16:10:35.906217+00:00",
  "isArchived": false,
  "version": "2560"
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
  "traceId": "9c6f50f1a1b2d07983b521f13084715a"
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
  "traceId": "7e2eaa7b07212741763ac77a89e3ae5e",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/customers/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/customers/253/archive` with `If-Match: "2551"`

Response: `200`

```json
{
  "id": 253,
  "code": "CUST-995291",
  "name": "CUST-995291 · T. Ū. 3.",
  "nameMasked": true,
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 420.5,
  "anonymisedAt": null,
  "isArchived": true,
  "version": "2553"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/customers/260/archive` with `If-Match: "2585"`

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
  "traceId": "41e291445a613ace0a366192b5ac6886"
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
  "traceId": "2e4397cb1f4db84417040188721c59e4",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/customers/{id}/restore`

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
  "traceId": "f16dcf681d7adec8583f39f6523608f0",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models`

**Typical: 201**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-0CF258F4",
  "name": "Model T-0CF258F4",
  "brandId": 1,
  "machineTypeId": 1
}
```

Response: `201` with `Location: /api/v1/fleet/machine-models/16`, `ETag: "2797"`

```json
{
  "id": 16,
  "code": "T-0CF258F4",
  "name": "Model T-0CF258F4",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": false,
  "version": "2797"
}
```

**Error: 422**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-CAB3D4A7",
  "name": "Model T-CAB3D4A7",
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
  "traceId": "27988e3cbdab2cae9fcb92e8d7c57d3a"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/machine-models`

```json
{
  "code": "T-981E2E60",
  "name": "Model T-981E2E60",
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
  "traceId": "360ea4e966b539f806be7de8c88156bd",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/machine-models/csv`

**Error: 401**

Request: `POST /api/v1/fleet/machine-models/csv`

```text
--04b5a008-1219-4945-bea2-c2a8b81e2d71
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--04b5a008-1219-4945-bea2-c2a8b81e2d71--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1bef3e99e8ca631fc9bb7e89ab21e6c9",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/machine-models/17/archive` with `If-Match: "2860"`

Response: `200`

```json
{
  "id": 17,
  "code": "T-981E2E60",
  "name": "Renamed T-981E2E60",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": true,
  "version": "2862"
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
  "traceId": "635e9f2a87de718abb14c65f78a64de3"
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
  "traceId": "bf3b4e67c00fe1b51da5e2bcd9f9ca7a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machine-models/{id}/restore`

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
  "traceId": "80d1b8e1dc87bf77ead74351f7685218",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines`

**Typical: 201**

Request: `POST /api/v1/fleet/machines`

```json
{
  "code": "TMCE48A3FAE5",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "fleetLabel": "Combine #726"
}
```

Response: `201` with `Location: /api/v1/fleet/machines/518`, `ETag: "2467"`

```json
{
  "id": 518,
  "code": "TMCE48A3FAE5",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #726",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2467"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machines`

```json
{
  "code": "TMCE48A3FAEZ",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "fleetLabel": "Combine #726"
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
  "traceId": "7cc4f8d245d71c7af8c7323820ebcb75"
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
  "traceId": "effe3e2147999da5b1382f8055805f61",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/csv`

**Error: 401**

Request: `POST /api/v1/fleet/machines/csv`

```text
--b9f13361-a988-4d23-a8f9-716e1365d1f4
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--b9f13361-a988-4d23-a8f9-716e1365d1f4--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d8ee38b8d74d6e376bf50808f2929ccc",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/machines/520/archive` with `If-Match: "2475"`

Response: `200`

```json
{
  "id": 520,
  "code": "TM93752C7921",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #568",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "decommissioned",
  "currentEngineHours": 0.0,
  "isArchived": true,
  "version": "2478"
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
  "traceId": "93617c3f18281e62aa8948416c2cca71"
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
  "traceId": "e95480606ffdd4e302ff6a19853726de",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/machines/{id}/readings`

**Typical: 201**

Request: `POST /api/v1/fleet/machines/521/readings`

```json
{
  "hours": 0,
  "readAt": "2026-09-01T16:10:27.4165444+00:00",
  "source": null
}
```

Response: `201` with `Location: /api/v1/fleet/machines/521/readings`

```json
{
  "reading": {
    "id": 2115,
    "readAt": "2026-09-01T16:10:27.416544+00:00",
    "hours": 0.0,
    "source": "manual",
    "recordedBy": "5db45d4e-2d17-44b9-9035-4105f0b160a7"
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
  "readAt": "2026-12-10T16:37:14.6317106+00:00",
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
  "traceId": "b77ceea2638dd755cf2bfb61868e1cdf"
}
```

**Error: 409**

Request: `POST /api/v1/fleet/machines/11/readings`

```json
{
  "hours": 451,
  "readAt": "2026-12-10T14:07:17.4285781+00:00",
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
  "traceId": "5483819e142c003b0476757c4081451b"
}
```

## `POST /api/v1/fleet/machines/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/fleet/machines/520/restore` with `If-Match: "2478"`

Response: `200`

```json
{
  "id": 520,
  "code": "TM93752C7921",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #568",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "active",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2482"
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
  "traceId": "d7e93758743afaef7b9352b09805206c",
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
      "partId": 9116417,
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
    "vin": "SO10BAE1F0000",
    "modelName": "Model SO10BAE1",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:09:30.585905+00:00",
    "completedAt": null,
    "machineDisplayName": "Model SO10BAE1 (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "6b229d56-0a17-42b6-bdbc-456e6109341e",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 39,
      "partId": 9116417,
      "oemPartNumber": "SO10BAE1-OIL",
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
  "detail": "The service work SOAEB83B-X is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "4e72668dd98524c9a4407ba5915db719"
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
  "traceId": "94501085ee1c53b05e036ffafdbfe563"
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
    "vin": "CN615F1ED0000",
    "modelName": "Kit model CN615F1ED",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "cancelled",
    "kitStatus": "released",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:09:09.79599+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CN615F1ED (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": "Duplicate",
  "createdBy": "ba809e97-60df-4d94-b405-968a61a64f0e",
  "kitReservedAt": null,
  "lines": [
    {
      "id": 33,
      "partId": 49,
      "oemPartNumber": "CN615F1E-REP",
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
  "traceId": "13010cf23dfc13ff2201c217ae7f5b0e"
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
  "traceId": "ad9f5f4b009e0fd67e9ea2d892e86412"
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
    "vin": "CP14A6BBD0000",
    "modelName": "Kit model CP14A6BBD",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "completed",
    "kitStatus": "issued",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:08:37.486096+00:00",
    "completedAt": "2026-12-10T16:08:39.627856+00:00",
    "machineDisplayName": "Kit model CP14A6BBD (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": 515.0,
  "cancelReason": null,
  "createdBy": "35fa57d9-3894-4f37-8620-a016213cddc5",
  "kitReservedAt": "2026-12-10T16:08:39.509539+00:00",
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
  "traceId": "18c8b4ae6649c446020ede77aabdc7cb"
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
  "traceId": "72471aa83df175bdfa52534a541e0faa"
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
    "vin": "CP14A6BBD0000",
    "modelName": "Kit model CP14A6BBD",
    "planName": null,
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "inProgress",
    "kitStatus": "reserved",
    "dueEngineHours": null,
    "createdAt": "2026-12-10T16:08:37.486096+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model CP14A6BBD (2022)",
    "totalNormHours": 0
  },
  "triggerEngineHours": 515.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "35fa57d9-3894-4f37-8620-a016213cddc5",
  "kitReservedAt": "2026-12-10T16:08:39.509539+00:00",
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
  "traceId": "d7271bf08d76294c409efe0c8e2e6297"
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
  "traceId": "e0fa1bc97a78aee4bdd63da4b9f16998"
}
```

## `POST /api/v1/fleet/service-works`

**Typical: 201**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "T-0CF258F4",
  "name": "Work T-0CF258F4",
  "normHours": 1.75,
  "modelId": 16,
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

Response: `201` with `Location: /api/v1/fleet/service-works/29`, `ETag: "2799"`

```json
{
  "id": 29,
  "code": "T-0CF258F4",
  "name": "Work T-0CF258F4",
  "normHours": 1.75,
  "modelId": 16,
  "brandId": null,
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
  "version": "2799",
  "normHoursReview": false
}
```

**Error: 422**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "T-E33F183F",
  "name": "Work T-E33F183F",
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
  "traceId": "86f83af1400f13461674e745ad001182"
}
```

**Error: 403**

Request: `POST /api/v1/fleet/service-works`

```json
{
  "code": "T-AB73652FK",
  "name": "Work T-AB73652F",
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
  "traceId": "a49f33f784929c2cd651c1cf372c7119",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/fleet/service-works/csv`

**Typical: 200**

Request: `POST /api/v1/fleet/service-works/csv?dryRun=true`

```text
--d3b9bd6f-c8ee-4214-b71e-2f04490b57e6
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=service-works.csv; filename*=utf-8''service-works.csv

code,name,norm_hours,model_code,brand_code,kit
T-DC7BE32F,Imported work,1.5,,CLAAS,CLAAS/0011534571*1; CLAAS/0001970050*18
T-DC7BE32FX,Broken work,1.5,,NOPE,CLAAS/UNKNOWN*1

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
--80c97904-7dd7-4015-892b-20a4f0ee781a
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--80c97904-7dd7-4015-892b-20a4f0ee781a--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "78cb9045f1d91cbf13d0ee82e33f76a4",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/service-works/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/fleet/service-works/30/archive` with `If-Match: "2805"`

Response: `200`

```json
{
  "id": 30,
  "code": "T-AB73652F",
  "name": "Work T-AB73652F",
  "normHours": 2.25,
  "modelId": null,
  "brandId": null,
  "kit": [
    {
      "partId": 202,
      "quantity": 2.0
    },
    {
      "partId": 203,
      "quantity": 1.0
    }
  ],
  "isArchived": true,
  "version": "2807",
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
  "traceId": "05e8ca7ab9deff0ae406f43a96b6f62c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/fleet/service-works/{id}/restore`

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
  "traceId": "d58e7df3ef4b527b84cde5cc195b61bb",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/fleet/customers/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/customers/254` with `If-Match: "2557"`

```json
{
  "code": "CUST-905975",
  "name": "Testas Ūkininkas 3F7835",
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5
}
```

Response: `200`

```json
{
  "id": 254,
  "code": "CUST-905975",
  "name": "Testas Ūkininkas 3F7835",
  "nameMasked": false,
  "kind": "individual",
  "regionWarehouseId": 1,
  "farmSizeHa": 12.5,
  "anonymisedAt": null,
  "isArchived": false,
  "version": "2559"
}
```

**Error: 422**

Request: `PUT /api/v1/fleet/customers/254` with `If-Match: "2560"`

```json
{
  "code": "CUST-905975",
  "name": "Testas Ūkininkas 3F7835",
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
  "traceId": "3ff5fa11a3bcfd3d175567fa4e932360"
}
```

**Error: 403**

Request: `PUT /api/v1/fleet/customers/253` with `If-Match: "2551"`

```json
{
  "code": "CUST-995291",
  "name": "Testas Ūkininkas 34F426",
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
  "traceId": "16129c8e1ace6d71d1952db187f2ba37"
}
```

## `PUT /api/v1/fleet/machine-models/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/machine-models/17` with `If-Match: "2858"`

```json
{
  "code": "T-981E2E60",
  "name": "Renamed T-981E2E60",
  "brandId": 1,
  "machineTypeId": 1
}
```

Response: `200`

```json
{
  "id": 17,
  "code": "T-981E2E60",
  "name": "Renamed T-981E2E60",
  "brandId": 1,
  "machineTypeId": 1,
  "isArchived": false,
  "version": "2860"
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
  "traceId": "cb26a577ba3271221a0938ff04d42401",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/fleet/machines/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/machines/521` with `If-Match: "2490"`

```json
{
  "code": "TM86A1707332",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "inactive",
  "fleetLabel": "Combine #138"
}
```

Response: `200`

```json
{
  "id": 521,
  "code": "TM86A1707332",
  "name": "Axion 870 (2021)",
  "fleetLabel": "Combine #138",
  "modelId": 1,
  "customerId": 1,
  "operatingConditionId": 1,
  "homeWarehouseId": 1,
  "manufactureYear": 2021,
  "commissionedOn": null,
  "status": "inactive",
  "currentEngineHours": 0.0,
  "isArchived": false,
  "version": "2493"
}
```

**Error: 422**

Request: `PUT /api/v1/fleet/machines/518` with `If-Match: "2467"`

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
  "fleetLabel": "Combine #726"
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
  "traceId": "e7a553c4a11c76e35ac2f4756f2608a2"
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
  "traceId": "edf318397c49f9d62b18970d6d504f70",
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
    "vin": "KEC5D4A6A0000",
    "modelName": "Kit model KEC5D4A6A",
    "planName": "Engine service",
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "status": "draft",
    "kitStatus": "reserving",
    "dueEngineHours": 500.0,
    "createdAt": "2026-12-10T16:07:22.845811+00:00",
    "completedAt": null,
    "machineDisplayName": "Kit model KEC5D4A6A (2022)",
    "totalNormHours": 2.5
  },
  "triggerEngineHours": 440.0,
  "completedEngineHours": null,
  "cancelReason": null,
  "createdBy": "7b1db0b8-9af3-423f-b392-210bf36e039e",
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
      "oemPartNumber": "KEC5D4A6-EXTRA",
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
      "partId": 9141070,
      "quantity": 1
    },
    {
      "partId": 9213099,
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
  "detail": "The part AR4D87EE-K-OFF is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "888def8eee7f502899d4a87e10644d22"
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
  "traceId": "ccceb47ac3c31bebcdc54545c57b34de"
}
```

## `PUT /api/v1/fleet/service-works/{id}`

**Typical: 200**

Request: `PUT /api/v1/fleet/service-works/31` with `If-Match: "2813"`

```json
{
  "code": "PLAN-27",
  "name": "Inspection T-93F61D05",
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
  "id": 31,
  "code": "PLAN-27",
  "name": "Inspection T-93F61D05",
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
  "version": "2815",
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
  "traceId": "f5a4b759f7470f118b810d506319847f",
  "code": "SS-AUTH-003"
}
```
