# Examples: inventory

Real exchanges of the `inventory` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/inventory.md).

## `GET /api/v1/inventory/adjustment-reasons`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons?search=CV2A78AC&pageSize=100`

Response: `200`

```json
{
  "items": [
    {
      "id": 7,
      "code": "CV2A78AC_OLD",
      "name": "Old",
      "direction": "OUT",
      "requiresNote": false,
      "isArchived": false,
      "version": "2366"
    }
  ],
  "page": 1,
  "pageSize": 100,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d587787942beb6b4712dfc51a2371b4a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/adjustment-reasons/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons/csv`

Response: `200`

```csv
﻿code,name,direction,requires_note
COUNT_CORRECTION,Stock count correction,BOTH,true
DAMAGED,Damaged in storage,OUT,false
EXPIRED,Expired or obsolete,OUT,false
FOUND,Found in storage,IN,false
GOODS_RECEIPT_ERROR,Goods receipt error,BOTH,true
LOST,Lost or missing,OUT,false
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6c89913a50bea69e85f505b32235e395",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/adjustment-reasons/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons/csv/template`

Response: `200`

```csv
﻿code,name,direction,requires_note
DAMAGED,Damaged in storage,OUT,false
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a2aa58b0c3b24b38ed4486657f8168ea",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/adjustment-reasons/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons/lookup`

Response: `200`

```json
[
  {
    "id": 1,
    "code": "COUNT_CORRECTION",
    "name": "Stock count correction",
    "detail": "BOTH"
  },
  {
    "id": 2,
    "code": "DAMAGED",
    "name": "Damaged in storage",
    "detail": "OUT"
  },
  {
    "id": 4,
    "code": "EXPIRED",
    "name": "Expired or obsolete",
    "detail": "OUT"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "226fda92baf144ee0316e484b5662326",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/adjustment-reasons/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons/1`

Response: `200` with `ETag: "830"`

```json
{
  "id": 1,
  "code": "COUNT_CORRECTION",
  "name": "Stock count correction",
  "direction": "BOTH",
  "requiresNote": true,
  "isArchived": false,
  "version": "830"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "de4a1dfd3a7e7dcec20dcc6d390b47dc",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/adjustment-reasons/{id}/history`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:07:27.879636+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Code",
          "from": null,
          "to": "COUNT_CORRECTION"
        },
        {
          "field": "Direction",
          "from": null,
          "to": "BOTH"
        },
        {
          "field": "Name",
          "from": null,
          "to": "Stock count correction"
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

**Error: 404**

Request: `GET /api/v1/inventory/adjustment-reasons/32000/history`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The record does not exist.",
  "code": "Catalog.NotFound",
  "traceId": "ecb411d8fc87b84f4133b9c3a359db96"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/adjustment-reasons/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "923a98873f72e06c51c933432f341acb",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/assignment-roles`

**Typical: 200**

Request: `GET /api/v1/inventory/assignment-roles?kind=warehouse`

Response: `200`

```json
[
  {
    "recordKind": "warehouse",
    "code": "KEEPER",
    "name": "Keeper",
    "grantsScope": true
  },
  {
    "recordKind": "warehouse",
    "code": "SERVICE_BASE",
    "name": "Service base",
    "grantsScope": true
  },
  {
    "recordKind": "warehouse",
    "code": "HUB_MANAGER",
    "name": "Hub manager",
    "grantsScope": false
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/assignment-roles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "126f1be169bc694ebf4a018d698549f4",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands`

**Typical: 200**

Request: `GET /api/v1/inventory/brands?search=CLAAS`

Response: `200`

```json
{
  "items": [
    {
      "id": 1,
      "code": "CLAAS",
      "name": "Claas",
      "countryCode": "DE",
      "isArchived": false,
      "version": "787"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/inventory/brands`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c099b5c91937d54d6cb5c4147badbefa",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/csv`

Response: `200`

```csv
﻿code,name,country_code
CASE,Case IH,US
CLAAS,Claas,DE
FENDT,Fendt,DE
JD,John Deere,US
LEMKEN,Lemken,DE
MF,Massey Ferguson,US
NH,New Holland,IT
…
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "81d7ed9621b63d6fd69c2cfea482afe1",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/csv/template`

Response: `200`

```csv
﻿code,name,country_code
CLAAS,CLAAS,DE
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "8e7d0bd7e7c61cf0db5067c67a2f1d3b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/lookup`

Response: `200`

```json
[
  {
    "id": 7,
    "code": "CASE",
    "name": "Case IH",
    "detail": "US"
  },
  {
    "id": 1,
    "code": "CLAAS",
    "name": "Claas",
    "detail": "DE"
  },
  {
    "id": 3,
    "code": "FENDT",
    "name": "Fendt",
    "detail": "DE"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "004603e54580e9dd3fd9797e2c5796f5",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/1`

Response: `200` with `ETag: "787"`

```json
{
  "id": 1,
  "code": "CLAAS",
  "name": "Claas",
  "countryCode": "DE",
  "isArchived": false,
  "version": "787"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c81cba2aabfa33d4ec3af5db50318a04",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/{id}/history`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/1/history`

Response: `200`

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0
}
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "9cfaaadc4d5c37279e822eb0d7552f33",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/{id}/responsibles`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/1/responsibles`

Response: `200`

```json
[
  {
    "employeeId": "00000000-0000-4000-8000-000000000001",
    "employeeCode": "E0001",
    "employeeName": "Tomas Radzevičius",
    "employeeActive": true,
    "role": "BRAND_MANAGER",
    "roleName": "Brand manager",
    "grantsScope": true
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/brands/1/responsibles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "27a89e24e17234429656e18ca759b7a1",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/direct-analogues`

**Typical: 200**

Request: `GET /api/v1/inventory/direct-analogues?partIds=1&warehouseId=1`

Response: `200`

```json
[
  {
    "partId": 1,
    "warehouseId": 1,
    "analogues": []
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/direct-analogues?partIds=EUR&warehouseId=1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c6145b4e262157416c94a1cd3cb1c19c",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/exceptional-demand`

**Typical: 200**

Request: `GET /api/v1/inventory/exceptional-demand?limit=500`

Response: `200`

```json
[
  {
    "movementId": 2,
    "occurredAt": "2026-12-03T16:07:31.266407+00:00",
    "warehouseCode": "KLP",
    "partId": 1,
    "oemPartNumber": "EX8BC913",
    "description": "Exceptional demand test part",
    "quantity": 100.0,
    "reason": "One-off export order",
    "detectionMethod": "manual",
    "flaggedAt": "2026-12-10T16:07:33.123727+00:00"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/exceptional-demand`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "be3c7f35b842aed23f755cfc0d27ffbb",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/exceptional-demand/candidates`

**Typical: 200**

Request: `GET /api/v1/inventory/exceptional-demand/candidates?warehouseId=3&limit=500`

Response: `200`

```json
[
  {
    "movementId": 2,
    "occurredAt": "2026-12-03T16:07:31.266407+00:00",
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 1,
    "oemPartNumber": "EX8BC913",
    "description": "Exceptional demand test part",
    "movementType": "ISSUE_SALE",
    "quantity": 100.0,
    "meanQuantity": 5.714,
    "stdDevQuantity": 21.604,
    "zScore": 4.36
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/exceptional-demand/candidates`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "62a9b1ef2f7a5dc46bdb4659a30e103f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/imports`

**Typical: 200**

Request: `GET /api/v1/inventory/imports`

Response: `200`

```json
{
  "items": [
    {
      "id": 4,
      "source": "partCatalog",
      "fileName": "catalogue_price_update_bad.csv",
      "status": "failed",
      "totalRows": 8,
      "validRows": 5,
      "errorRows": 3,
      "loadedRows": 0,
      "uploadedBy": "00000000-0000-4000-8000-000000000001",
      "uploadedAt": "2026-12-10T16:07:35.592903+00:00",
      "processedAt": "2026-12-10T16:07:35.592903+00:00",
      "message": "3 of 8 rows invalid (37.5%) > threshold 5.0%: nothing loaded"
    },
    {
      "id": 3,
      "source": "demandHistory",
      "fileName": "erp_demand_corrections.csv",
      "status": "failed",
      "totalRows": 47,
      "validRows": 37,
      "errorRows": 10,
      "loadedRows": 0,
      "uploadedBy": "00000000-0000-4000-8000-000000000009",
      "uploadedAt": "2026-12-10T16:07:35.592903+00:00",
      "processedAt": "2026-12-10T16:07:35.592903+00:00",
      "message": "10 of 47 rows invalid (21.3%) > threshold 5.0%: nothing loaded"
    },
    {
      "id": 2,
      "source": "demandHistory",
      "fileName": "erp_demand_history_2y.csv",
      "status": "loaded",
      "totalRows": 24388,
      "validRows": 24388,
      "errorRows": 0,
      "loadedRows": 24388,
      "uploadedBy": "00000000-0000-4000-8000-000000000009",
      "uploadedAt": "2026-12-10T16:07:35.592903+00:00",
      "processedAt": "2026-12-10T16:07:35.592903+00:00",
      "message": "24388 rows: 24388 loaded/updated, 0 invalid, 0 duplicates skipped"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 4
}
```

**Error: 401**

Request: `GET /api/v1/inventory/imports`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "75526385ab559638cd62c0383c96e984",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/imports/export`

**Typical: 200**

Request: `GET /api/v1/inventory/imports/export?source=demandHistory`

Response: `200`

```csv
﻿doc_date,warehouse_code,brand_code,oem_part_number,quantity,doc_ref
```

**Error: 401**

Request: `GET /api/v1/inventory/imports/export?source=EUR`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "53ce1ec332253c1d4922d07fc4d061ff",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/imports/template`

**Typical: 200**

Request: `GET /api/v1/inventory/imports/template?source=partCatalog`

Response: `200`

```csv
﻿brand_code,oem_part_number,description,category_code,uom_code,weight_kg,unit_cost,condition_based,manufacturer_code
JD,RE504836,Oil filter element,OIL_FILTER,PCS,0.450,18.90,false,
```

**Error: 401**

Request: `GET /api/v1/inventory/imports/template?source=EUR`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "fed559dbca0a79705b4d25e25b3872fe",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/imports/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/imports/1`

Response: `200`

```json
{
  "batch": {
    "id": 1,
    "source": "partCatalog",
    "fileName": "erp_parts_catalogue_export.csv",
    "status": "loaded",
    "totalRows": 232,
    "validRows": 232,
    "errorRows": 0,
    "loadedRows": 232,
    "uploadedBy": "00000000-0000-4000-8000-000000000009",
    "uploadedAt": "2026-12-10T16:07:35.592903+00:00",
    "processedAt": "2026-12-10T16:07:35.592903+00:00",
    "message": "232 rows: 232 loaded/updated, 0 invalid, 0 duplicates skipped"
  },
  "errors": [],
  "errorCount": 0
}
```

**Error: 401**

Request: `GET /api/v1/inventory/imports/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7ac1475d6483dfa57cfd0bc96ffd3c1a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers`

Response: `200`

```json
{
  "items": [
    {
      "id": 2,
      "code": "BOSCH",
      "name": "Robert Bosch",
      "countryCode": "DE",
      "website": "https://www.bosch.com",
      "isArchived": false,
      "version": "988"
    },
    {
      "id": 3,
      "code": "DONALDSON",
      "name": "Donaldson",
      "countryCode": "US",
      "website": "https://www.donaldson.com",
      "isArchived": false,
      "version": "988"
    },
    {
      "id": 1,
      "code": "MANN",
      "name": "MANN+HUMMEL",
      "countryCode": "DE",
      "website": "https://www.mann-hummel.com",
      "isArchived": false,
      "version": "988"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 3
}
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "563dd75a610436889548880add2c99f0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/csv`

Response: `200`

```csv
﻿code,name,country_code,website
BOSCH,Robert Bosch,DE,https://www.bosch.com
DONALDSON,Donaldson,US,https://www.donaldson.com
MANN,MANN+HUMMEL,DE,https://www.mann-hummel.com
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3121036a0ab5b61091c5d1e3281767c0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/csv/template`

Response: `200`

```csv
﻿code,name,country_code,website
MANN,MANN+HUMMEL,DE,https://www.mann-hummel.com
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "0f21b4c0b5f418dae8e7306dbf1665ca",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/lookup`

Response: `200`

```json
[
  {
    "id": 2,
    "code": "BOSCH",
    "name": "Robert Bosch",
    "detail": "DE"
  },
  {
    "id": 3,
    "code": "DONALDSON",
    "name": "Donaldson",
    "detail": "US"
  },
  {
    "id": 1,
    "code": "MANN",
    "name": "MANN+HUMMEL",
    "detail": "DE"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a034c9a16517c1b6f58a475f45cc57ac",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/1`

Response: `200` with `ETag: "988"`

```json
{
  "id": 1,
  "code": "MANN",
  "name": "MANN+HUMMEL",
  "countryCode": "DE",
  "website": "https://www.mann-hummel.com",
  "isArchived": false,
  "version": "988"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "56d50d0f6ee76e9006c24f4465038851",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/{id}/history`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:07:42.348667+00:00",
      "action": "created",
      "actor": "SmartSpare A.",
      "changes": [
        {
          "field": "Code",
          "from": null,
          "to": "MANN"
        },
        {
          "field": "Country",
          "from": null,
          "to": "DE"
        },
        {
          "field": "Name",
          "from": null,
          "to": "MANN+HUMMEL"
        }
      ],
      "reason": "GDPR Art. 17 erasure request"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a7b73e16aea3dd6413958d24d12f76bc",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/manufacturers/{id}/responsibles`

**Typical: 200**

Request: `GET /api/v1/inventory/manufacturers/1/responsibles`

Response: `200`

```json
[]
```

**Error: 401**

Request: `GET /api/v1/inventory/manufacturers/1/responsibles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "61ac9794d363ab67103b8b953be00b5a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/movements`

**Typical: 200**

Request: `GET /api/v1/inventory/movements?partId=18`

Response: `200`

```json
{
  "items": [
    {
      "id": 20,
      "occurredAt": "2026-12-10T16:08:07.066061+00:00",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 18,
      "oemPartNumber": "SQ3E29D3-050",
      "movementType": "OPENING_BALANCE",
      "quantity": 3.0,
      "document": null,
      "note": "Test stock"
    },
    {
      "id": 21,
      "occurredAt": "2026-12-10T16:08:07.060948+00:00",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 18,
      "oemPartNumber": "SQ3E29D3-050",
      "movementType": "ADJUSTMENT_IN",
      "quantity": 2.0,
      "document": null,
      "note": "Stock count surplus"
    }
  ],
  "page": 1,
  "pageSize": 50,
  "totalCount": 2
}
```

**Error: 400**

Request: `GET /api/v1/inventory/movements?from=2026-11-02T00:00:00Z&to=2026-11-01T00:00:00Z`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "To": [
      "'To' must be after 'From'."
    ]
  },
  "code": "Validation",
  "traceId": "9ef4f171d5f5ed332243b3f5d3921e07"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/movements`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "639f475faf81b79cc145e87b3201709f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/part-analogues/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/part-analogues/csv`

Response: `200`

```csv
﻿brand_code,oem_part_number,analogue_brand_code,analogue_oem_part_number,link_type,scaling_factor,valid_from,note
CLAAS,0007000090,CLAAS,0007000094,interchangeable,1,2024-11-25,"Aftermarket equivalent, demo story (8k)"
CLAAS,0007000149,CLAAS,0007000047,supersedes,1,2026-09-14,"New number from the manufacturer, demo story (8k)"
JD,RE900001,JD,RE500184,supersedes,1.2,2026-12-10,
```

**Error: 401**

Request: `GET /api/v1/inventory/part-analogues/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e5aedb106e65166c3ad10d1c6f649b6a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/part-analogues/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/part-analogues/csv/template`

Response: `200`

```csv
﻿brand_code,oem_part_number,analogue_brand_code,analogue_oem_part_number,link_type,scaling_factor,valid_from,note
JD,RE504836,MANN,W1170-12,interchangeable,1,2026-11-28,OEM and aftermarket
```

**Error: 401**

Request: `GET /api/v1/inventory/part-analogues/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ff0d5a5a8486d3be4e85c0fbd82f6827",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/part-categories`

**Typical: 200**

Request: `GET /api/v1/inventory/part-categories`

Response: `200`

```json
[
  {
    "id": 10,
    "code": "AIR_FILTER",
    "name": "Air filters"
  },
  {
    "id": 17,
    "code": "BEARINGS",
    "name": "Bearings"
  },
  {
    "id": 19,
    "code": "BELTS",
    "name": "Belts"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/part-categories`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2add6a49a09b6ffb8f369adbbd21c34e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts`

**Typical: 200**

Request: `GET /api/v1/inventory/parts?search=ZQAA8D85-200`

Response: `200`

```json
{
  "items": [
    {
      "id": 2,
      "brandCode": "JD",
      "oemPartNumber": "ZQAA8D85-200",
      "description": "Clamp",
      "categoryName": "Engine oil filters",
      "unitOfMeasure": "PCS",
      "unitCost": 18.4,
      "brandId": 2,
      "categoryId": 13,
      "categoryCode": "OIL_FILTER",
      "uomId": 1,
      "weightKg": null,
      "isConditionBased": false,
      "manufacturerId": null,
      "manufacturerCode": null,
      "isArchived": false,
      "version": "1717"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/inventory/parts?page=0`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "The page starts at 1 and holds 1 to 100 records.",
  "code": "Catalog.InvalidPaging",
  "traceId": "570d167c1d9ece58a04962a866db5532"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/parts`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b6f1e52ecadfcd35df93f1fc2818db99",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/lookup?search=RE`

Response: `200`

```json
[
  {
    "id": 3,
    "code": "KE2659BD-REP",
    "name": "Kit flow test part",
    "detail": "JD"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/parts/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "00144db750d1448155e29aefc407b854",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/3`

Response: `200`

```json
{
  "id": 3,
  "brandCode": "JD",
  "brandName": "John Deere",
  "oemPartNumber": "ZQ610ADC-300",
  "description": "Old belt",
  "categoryCode": "OIL_FILTER",
  "categoryName": "Engine oil filters",
  "unitOfMeasure": "PCS",
  "weightKg": null,
  "unitCost": 18.4,
  "isConditionBased": false,
  "isActive": false,
  "stock": []
}
```

**Error: 404**

Request: `GET /api/v1/inventory/parts/999999999`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "Part 999999999 does not exist.",
  "code": "Inventory.PartNotFound",
  "traceId": "5db3e9db89a00d96a27e01006793ddea"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/parts/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6637564b1ef047229c94451fa4e5932f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/{id}/analogues`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/10/analogues`

Response: `200`

```json
{
  "part": {
    "id": 10,
    "brandCode": "JD",
    "oemPartNumber": "A888A25-22",
    "description": "Analogue test part",
    "isArchived": false
  },
  "links": [],
  "group": [
    {
      "id": 10,
      "brandCode": "JD",
      "oemPartNumber": "A888A25-22",
      "description": "Analogue test part",
      "isArchived": false
    }
  ],
  "chain": [
    {
      "id": 10,
      "brandCode": "JD",
      "oemPartNumber": "A888A25-22",
      "description": "Analogue test part",
      "isArchived": false
    }
  ]
}
```

**Error: 401**

Request: `GET /api/v1/inventory/parts/1/analogues`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "76997f33e7add8a3667e7ed564b2116f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/{id}/direct-analogues`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/1/direct-analogues?warehouseId=1`

Response: `200`

```json
{
  "partId": 1,
  "warehouseId": 1,
  "analogues": []
}
```

**Error: 401**

Request: `GET /api/v1/inventory/parts/1/direct-analogues?warehouseId=1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "bd6c412e7e10c98d14f3d7d1edc20507",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/{id}/history`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:07:35.68566+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "brand id",
          "from": null,
          "to": "5"
        },
        {
          "field": "Category",
          "from": null,
          "to": "9"
        },
        {
          "field": "Description",
          "from": null,
          "to": "Cab filters - heavy duty"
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

Request: `GET /api/v1/inventory/parts/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e66d5f6d703f1b4ed17557e08d298582",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts/{id}/responsibles`

**Typical: 200**

Request: `GET /api/v1/inventory/parts/1/responsibles`

Response: `200`

```json
[]
```

**Error: 401**

Request: `GET /api/v1/inventory/parts/1/responsibles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "dab46618124570ed91c6f31bdb0ec97b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/stock`

**Typical: 200**

Request: `GET /api/v1/inventory/stock?search=SQDB6426&status=belowSafety`

Response: `200`

```json
{
  "items": [
    {
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 13,
      "brandCode": "JD",
      "oemPartNumber": "SQDB6426-002",
      "description": "Stock test part",
      "unitOfMeasure": "PCS",
      "onHand": 3.0,
      "reserved": 0.0,
      "available": 3.0,
      "safetyStock": 5.0,
      "maxStock": null,
      "inTransit": 0,
      "status": "belowSafety",
      "lastMovementAt": "2026-12-10T16:07:59.768711+00:00"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/inventory/stock?status=low`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Status": [
      "'Status' must be one of: out, belowSafety, ok, aboveMax."
    ]
  },
  "code": "Validation",
  "traceId": "c63d47c7de87aa9e9fcccfcafef81411"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/stock`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "75549bcfe05cf76c673b759a84f9ec99",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/stock/{warehouseId}/{partId}`

**Typical: 200**

Request: `GET /api/v1/inventory/stock/3/30`

Response: `200` with `ETag: "1971"`

```json
{
  "stock": {
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 30,
    "brandCode": "JD",
    "oemPartNumber": "AR4DC1D0-ACTIVE",
    "description": "Parity test part",
    "unitOfMeasure": "PCS",
    "onHand": 0,
    "reserved": 0,
    "available": 0,
    "safetyStock": 0.0,
    "maxStock": null,
    "inTransit": 0,
    "status": "out",
    "lastMovementAt": null
  },
  "binLocation": null,
  "version": "1971",
  "reservations": [],
  "recentMovements": [],
  "adjustBlockedBy": null,
  "levelsSetByPlanner": false,
  "levelsSetBy": null,
  "levelsSetAt": null
}
```

**Error: 404**

Request: `GET /api/v1/inventory/stock/3/21`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The part is not stocked in this warehouse.",
  "code": "Inventory.StockPositionNotFound",
  "traceId": "c3abe72d0f4dfe887482d13c5486fd70"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/stock/1/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "4fa58f90118473cf6beae2f2f2d43a4f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/transfers`

**Typical: 200**

Request: `GET /api/v1/inventory/transfers?status=proposed&warehouseId=5&pageSize=100`

Response: `200`

```json
{
  "items": [
    {
      "id": 2,
      "number": "TR-2026-000002",
      "fromWarehouseId": 3,
      "fromWarehouseCode": "KLP",
      "toWarehouseId": 5,
      "toWarehouseCode": "PNV",
      "status": "proposed",
      "isUrgent": false,
      "lineCount": 1,
      "totalQuantity": 1.0,
      "createdAt": "2026-12-10T16:07:50.924374+00:00",
      "updatedAt": "2026-12-10T16:07:50.924374+00:00"
    }
  ],
  "page": 1,
  "pageSize": 100,
  "totalCount": 1
}
```

**Error: 400**

Request: `GET /api/v1/inventory/transfers?status=open`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Status": [
      "'Status' must be one of: proposed, approved, dispatched, received, cancelled."
    ]
  },
  "code": "Validation",
  "traceId": "44bb27e370b48fcc3f05838197db7d2a"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/transfers`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "246b07f1f86e0aa1c7fd97431152d27e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/transfers/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/transfers/1`

Response: `200`

```json
{
  "order": {
    "id": 1,
    "number": "TR-2026-000001",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "proposed",
    "isUrgent": false,
    "lineCount": 1,
    "totalQuantity": 11.0,
    "createdAt": "2026-12-10T16:07:49.45747+00:00",
    "updatedAt": "2026-12-10T16:07:49.45747+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ8173EB-001",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 11.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 20.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "63cac8ab-14a7-4371-813e-8a779b57f3f0",
      "at": "2026-12-10T16:07:49.45747+00:00"
    }
  ],
  "cancelReason": null,
  "allowedActions": []
}
```

**Error: 404**

Request: `GET /api/v1/inventory/transfers/999999999`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The transfer order does not exist.",
  "code": "Inventory.TransferNotFound",
  "traceId": "e1bb29e78322a8d2304df3781ece7d7d"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/transfers/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "dfaee9c8a6277360c341e03f60e5c0a5",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/units-of-measure`

**Typical: 200**

Request: `GET /api/v1/inventory/units-of-measure`

Response: `200`

```json
[
  {
    "id": 4,
    "code": "KG",
    "name": "Kilogram"
  },
  {
    "id": 3,
    "code": "L",
    "name": "Litre"
  },
  {
    "id": 5,
    "code": "M",
    "name": "Metre"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/units-of-measure`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "efb6fefe7a2b8d498e914ef09b2d665b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouse-routes/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouse-routes/csv`

Response: `200`

```csv
﻿from_code,to_code,distance_km,transit_hours,transport_cost_eur
KLP,KNS,212,18.1,45.29
KLP,MRJ,250,19.1,50.71
KLP,PNV,210,18,45
KLP,SIA,155,16.4,37.14
KLP,UTN,330,21.4,62.14
KLP,VLN,311,20.9,59.43
KNS,KLP,212,18.1,45.29
…
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouse-routes/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "de05886cdc561e4ac3d44db71952d904",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouse-routes/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouse-routes/csv/template`

Response: `200`

```csv
﻿from_code,to_code,distance_km,transit_hours,transport_cost_eur
VLN,KLP,311,5.5,145
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouse-routes/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b8021c032123bf07a6c9de4d4f069a33",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouse-routes/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouse-routes/lookup`

Response: `200`

```json
[
  {
    "fromWarehouseId": 3,
    "fromCode": "KLP",
    "fromName": "Klaipėda Regional Depot",
    "toWarehouseId": 2,
    "toCode": "KNS",
    "toName": "Kaunas Regional Depot",
    "transitHours": 18.1
  },
  {
    "fromWarehouseId": 3,
    "fromCode": "KLP",
    "fromName": "Klaipėda Regional Depot",
    "toWarehouseId": 6,
    "toCode": "MRJ",
    "toName": "Marijampolė Regional Depot",
    "transitHours": 19.1
  },
  {
    "fromWarehouseId": 3,
    "fromCode": "KLP",
    "fromName": "Klaipėda Regional Depot",
    "toWarehouseId": 5,
    "toCode": "PNV",
    "toName": "Panevėžys Regional Depot",
    "transitHours": 18.0
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouse-routes/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a25496f43c0b9ab515926dda236222f8",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses`

Response: `200`

```json
{
  "items": [
    {
      "id": 3,
      "code": "KLP",
      "name": "Klaipėda Regional Depot",
      "city": "Klaipėda",
      "address": null,
      "isCentralHub": false,
      "latitude": 55.70329,
      "longitude": 21.14427,
      "isArchived": false,
      "version": "817",
      "isActive": true
    },
    {
      "id": 2,
      "code": "KNS",
      "name": "Kaunas Regional Depot",
      "city": "Kaunas",
      "address": null,
      "isCentralHub": false,
      "latitude": 54.89852,
      "longitude": 23.90359,
      "isArchived": false,
      "version": "817",
      "isActive": true
    },
    {
      "id": 6,
      "code": "MRJ",
      "name": "Marijampolė Regional Depot",
      "city": "Marijampolė",
      "address": null,
      "isCentralHub": false,
      "latitude": 54.5599,
      "longitude": 23.3541,
      "isArchived": false,
      "version": "817",
      "isActive": true
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 7
}
```

**Error: 403**

Request: `GET /api/v1/inventory/warehouses`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "1877328aab9fbfa1e0b440368c9c77eb",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e7c0d8acd84eb941fe64cf867abcda36",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/csv`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/csv`

Response: `200`

```csv
﻿code,name,city,address,is_central_hub,latitude,longitude
KLP,Klaipėda Regional Depot,Klaipėda,,no,55.70329,21.14427
KNS,Kaunas Regional Depot,Kaunas,,no,54.89852,23.90359
MRJ,Marijampolė Regional Depot,Marijampolė,,no,54.55990,23.35410
PNV,Panevėžys Regional Depot,Panevėžys,,no,55.73480,24.35750
SIA,Šiauliai Regional Depot,Šiauliai,,no,55.93490,23.31370
UTN,Utena Regional Depot,Utena,,no,55.49764,25.59918
VLN,Vilnius Central Hub,Vilnius,,yes,54.68716,25.27965
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "81996d4c7758bd9d41bcafbcb90e4647",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/csv/template`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/csv/template`

Response: `200`

```csv
﻿code,name,city,address,is_central_hub,latitude,longitude
KLP,Klaipėda Regional Depot,Klaipėda,Pramonės g. 1,no,55.70329,21.14427
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "58ba4d7bbedb58d7b86338a83ae5f359",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/lookup`

Response: `200`

```json
[
  {
    "id": 3,
    "code": "KLP",
    "name": "Klaipėda Regional Depot",
    "detail": "Klaipėda"
  },
  {
    "id": 2,
    "code": "KNS",
    "name": "Kaunas Regional Depot",
    "detail": "Kaunas"
  },
  {
    "id": 6,
    "code": "MRJ",
    "name": "Marijampolė Regional Depot",
    "detail": "Marijampolė"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "592d256499fa8c02408c3e0ec1ac53fd",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/{id}`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/1`

Response: `200` with `ETag: "817"`

```json
{
  "id": 1,
  "code": "VLN",
  "name": "Vilnius Central Hub",
  "city": "Vilnius",
  "address": null,
  "isCentralHub": true,
  "latitude": 54.68716,
  "longitude": 25.27965,
  "isArchived": false,
  "version": "817",
  "isActive": true
}
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b308eab31c07f1c5da994345d27501a9",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/{id}/history`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/1/history`

Response: `200`

```json
{
  "items": [],
  "page": 1,
  "pageSize": 20,
  "totalCount": 0
}
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e2e3755e49cd55fb94f5ec8182c87b25",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/{id}/responsibles`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/1/responsibles`

Response: `200`

```json
[
  {
    "employeeId": "00000000-0000-4000-8000-000000000008",
    "employeeCode": "E0008",
    "employeeName": "Rūta Jankauskaitė",
    "employeeActive": true,
    "role": "KEEPER",
    "roleName": "Keeper",
    "grantsScope": true
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/1/responsibles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3996db592ea2374eb8ded4edee4e7ba9",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/{id}/routes`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/10/routes`

Response: `200`

```json
[
  {
    "fromWarehouseId": 10,
    "fromCode": "RVDMEWR",
    "toWarehouseId": 11,
    "toCode": "RLDHGFM",
    "distanceKm": 120.5,
    "transitHours": 2.5,
    "transportCostEur": 75.0,
    "isArchived": false,
    "openTransfers": 0,
    "version": "1608"
  }
]
```

**Error: 401**

Request: `GET /api/v1/inventory/warehouses/1/routes`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2eb71e4ed99f7ee2cafd2349da3c8512",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/adjustment-reasons`

**Typical: 201**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CT8998DB_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false
}
```

Response: `201` with `Location: /api/v1/inventory/adjustment-reasons/10`, `ETag: "1664"`

```json
{
  "id": 10,
  "code": "CT8998DB_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1664"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CT02324F_SCRAP",
  "name": "Again",
  "direction": "OUT",
  "requiresNote": false
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Another record already has this code.",
  "code": "Catalog.CodeTaken",
  "traceId": "2ab90dd3f1c686ea88a385101f429bec"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CT02324F_X",
  "name": "",
  "direction": "SIDEWAYS",
  "requiresNote": false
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
    "Name": [
      "'Name' must not be empty."
    ],
    "Direction": [
      "Choose IN, OUT or BOTH."
    ]
  },
  "code": "Validation",
  "traceId": "94b9b6b53fac66cc25bf24ac21d92705"
}
```

## `POST /api/v1/inventory/adjustment-reasons/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/csv?dryRun=false`

```text
--4b5dbf76-f6b5-495b-a9e3-63ea4d1d6dbb
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name,direction,requires_note
CV2A78AC_OLD,Old,out,false

--4b5dbf76-f6b5-495b-a9e3-63ea4d1d6dbb--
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

**Error: 400**

Request: `POST /api/v1/inventory/adjustment-reasons/csv?dryRun=false`

```text
--0376e766-5183-426d-a9fb-1b643213f7d2
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name
A,B

--0376e766-5183-426d-a9fb-1b643213f7d2--
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "The header must name exactly these columns: code, name, direction, requires_note. Missing: direction, requires_note.",
  "code": "MasterData.CsvHeader",
  "traceId": "704f5ea99509f5416eecf5fb3f29b687"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/adjustment-reasons/csv?dryRun=false`

```text
--357fedf0-1634-4ebd-8da2-ef43a738fae8
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name,direction,requires_note
CV77DD84_Z,Z,in,false

--357fedf0-1634-4ebd-8da2-ef43a738fae8--
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "b90270220a012c4125b129f93b566608",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/inventory/adjustment-reasons/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/7/archive` with `If-Match: "2366"`

Response: `200`

```json
{
  "id": 7,
  "code": "CV2A78AC_OLD",
  "name": "Old",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": true,
  "version": "2368"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/adjustment-reasons/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "f396edb895cc718f5db712db97b50d02",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/adjustment-reasons/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/10/restore` with `If-Match: "1668"`

Response: `200`

```json
{
  "id": 10,
  "code": "CT8998DB_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1670"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/adjustment-reasons/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6ea1399647d9f88ff88d0e1794c0807a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands`

**Typical: 201**

Request: `POST /api/v1/inventory/brands`

```json
{
  "code": "KA9EAa",
  "name": "New brand",
  "countryCode": "de"
}
```

Response: `201` with `Location: /api/v1/inventory/brands/9`, `ETag: "2058"`

```json
{
  "id": 9,
  "code": "KA9EAA",
  "name": "New brand",
  "countryCode": "DE",
  "isArchived": false,
  "version": "2058"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/brands`

```json
{
  "code": "KADC7k",
  "name": "Keeper's brand",
  "countryCode": "DE"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "898d35b82ee733e994fd7b5bd5060a5a",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/brands`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3179a60eaff5cbc438619eb5d3dcf517",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/brands/csv?dryRun=false`

```text
--d01e5979-cd88-4916-98ce-ed94e7d55802
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=brands.csv; filename*=utf-8''brands.csv

code,name,country_code
K8B4EC1,Imported one,DE
K8B4EC2,Imported two,IT

…
```

Response: `200`

```json
{
  "dryRun": false,
  "applied": true,
  "rows": 2,
  "created": 2,
  "updated": 0,
  "unchanged": 0,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/inventory/brands/csv`

```text
--4e573bdc-c617-4e98-aa41-b5c783525b80
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--4e573bdc-c617-4e98-aa41-b5c783525b80--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "81786a028f4400ede6edc9a3648e700d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/brands/16/archive` with `If-Match: "2175"`

Response: `200`

```json
{
  "id": 16,
  "code": "KC27AF",
  "name": "Brand KC27AF",
  "countryCode": "DE",
  "isArchived": true,
  "version": "2204"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/brands/15/archive` with `If-Match: "2167"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "1 active part(s)",
    "1 responsible employee(s); remove them on the Responsibilities page first"
  ],
  "traceId": "c919bb61d5970ea035edff44351313f3"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/brands/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "426bb024f89d4e69477c4f9d3d7a5c0b",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/{id}/restore`

**Error: 401**

Request: `POST /api/v1/inventory/brands/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "faa62606b7958b51cb72252ab72495ba",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/exceptional-demand/flag`

**Typical: 204**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:07:31.266407+00:00",
  "reason": "One-off export order"
}
```

Response: `204`, no body

**Error: 409**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:07:31.266407+00:00",
  "reason": "One-off export order"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The demand line is flagged already.",
  "code": "Inventory.DemandAlreadyFlagged",
  "traceId": "d0d35f13213ec60fde5a4036e6a57469"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:07:31.266407+00:00",
  "reason": "One-off export order"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "679e1e8a371c4fd3e28eca033e30b2d6",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/inventory/exceptional-demand/unflag`

**Typical: 204**

Request: `POST /api/v1/inventory/exceptional-demand/unflag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:07:31.266407+00:00",
  "reason": "Regular customer order"
}
```

Response: `204`, no body

**Error: 404**

Request: `POST /api/v1/inventory/exceptional-demand/unflag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:07:31.266407+00:00",
  "reason": "Regular customer order"
}
```

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The demand line is not flagged as exceptional.",
  "code": "Inventory.DemandNotFlagged",
  "traceId": "c0039b54dfb50465ce668b0546a7188b"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/exceptional-demand/unflag`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a6d9a6c21950975567c24bf7dcd7c589",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/imports`

**Typical: 201**

Request: `POST /api/v1/inventory/imports`

```text
--f16c25c8-0f92-43df-bd2b-8b2b37e65a1c
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

partCatalog
--f16c25c8-0f92-43df-bd2b-8b2b37e65a1c
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IM2F081F.csv; filename*=utf-8''IM2F081F.csv
…
```

Response: `201` with `Location: /api/v1/inventory/imports/9`

```json
{
  "batch": {
    "id": 9,
    "source": "partCatalog",
    "fileName": "IM2F081F.csv",
    "status": "loaded",
    "totalRows": 1,
    "validRows": 1,
    "errorRows": 0,
    "loadedRows": 1,
    "uploadedBy": "18f0fa6a-ac06-43cd-b95a-85b867fadd92",
    "uploadedAt": "2026-12-10T16:07:33.628788+00:00",
    "processedAt": "2026-12-10T16:07:33.628788+00:00",
    "message": "1 rows: 1 loaded/updated, 0 invalid, 0 duplicates skipped"
  },
  "errors": [],
  "errorCount": 0
}
```

**Error: 409**

Request: `POST /api/v1/inventory/imports`

```text
--7937d1fc-f38a-4ab1-a861-9dfc8dab5d8d
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

demandHistory
--7937d1fc-f38a-4ab1-a861-9dfc8dab5d8d
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IM2F081F.csv; filename*=utf-8''IM2F081F.csv
…
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "This file was imported before (same content). Change the file or open the earlier batch.",
  "code": "Inventory.ImportDuplicate",
  "traceId": "177dcbb656afcec94ac8e1c91a341d01"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/imports`

```text
--60dd9fe6-5b12-433c-9f11-0f08e2ced786
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

partCatalog
--60dd9fe6-5b12-433c-9f11-0f08e2ced786
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IMBD636A.csv; filename*=utf-8''IMBD636A.csv
…
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "The header must name exactly these columns: brand_code, oem_part_number, description, category_code, uom_code, weight_kg, unit_cost, condition_based. Optional: manufacturer_code. Missing: brand_code, oem_part_number, description, category_code, uom_code, weight_kg, unit_cost, condition_based. Unknown: brand, part.",
  "code": "Inventory.ImportHeader",
  "traceId": "ecc0d591e07953668c32c3fc75629548"
}
```

## `POST /api/v1/inventory/manufacturers`

**Typical: 201**

Request: `POST /api/v1/inventory/manufacturers`

```json
{
  "code": "P6BE516A",
  "name": "Maker A",
  "countryCode": "DE",
  "website": null
}
```

Response: `201` with `Location: /api/v1/inventory/manufacturers/1`, `ETag: "1697"`

```json
{
  "id": 1,
  "code": "P6BE516A",
  "name": "Maker A",
  "countryCode": "DE",
  "website": null,
  "isArchived": false,
  "version": "1697"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/manufacturers`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "8b9c0b83298c157535553d33ce781e66",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/csv`

**Error: 401**

Request: `POST /api/v1/inventory/manufacturers/csv`

```text
--07b9107f-a99e-4758-975f-f3097a912c1d
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--07b9107f-a99e-4758-975f-f3097a912c1d--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "9707615fbfc45ec624705e76b3ce05f8",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/{id}/archive`

**Error: 409**

Request: `POST /api/v1/inventory/manufacturers/1/archive` with `If-Match: "2155"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "1 active part(s)"
  ],
  "traceId": "4926fef2abff03f78fecf406da175b2f"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/manufacturers/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "cced1ca55a7435a95f0ace61f7f4fe57",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/{id}/restore`

**Error: 401**

Request: `POST /api/v1/inventory/manufacturers/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "03926e3f05e15c68d20bc927cefd435a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/part-analogues`

**Typical: 201**

Request: `POST /api/v1/inventory/part-analogues`

```json
{
  "partId": 9,
  "analoguePartId": 8,
  "linkType": "supersedes",
  "scalingFactor": 1,
  "validFrom": null,
  "note": null
}
```

Response: `201` with `Location: /api/v1/inventory/part-analogues/1`

```json
{
  "id": 1,
  "partId": 9,
  "analoguePartId": 8,
  "linkType": "supersedes",
  "scalingFactor": 1.0,
  "validFrom": "2026-12-10",
  "note": null,
  "version": "2001"
}
```

**Error: 422**

Request: `POST /api/v1/inventory/part-analogues`

```json
{
  "partId": 24,
  "analoguePartId": 24,
  "linkType": "interchangeable",
  "scalingFactor": 1,
  "validFrom": null,
  "note": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "A part cannot be its own analogue.",
  "code": "SS502",
  "traceId": "54fb3dc66a77fc41e17cac8f9b844f28"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/part-analogues`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "78d9df35919a303adad723d32c9638af",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/part-analogues/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/part-analogues/csv?dryRun=false`

```text
--b648f457-6d63-4503-b2a8-1fbbeb9c2317
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=analogues.csv; filename*=utf-8''analogues.csv

brand_code,oem_part_number,analogue_brand_code,analogue_oem_part_number,link_type,scaling_factor,valid_from,note
JD,ACA0935-30,JD,ACA0935-31,interchangeable,1,2026-11-01,OEM and aftermarket
JD,ACA0935-32,JD,ACA0935-30,supersedes,1.2,2026-11-15,

…
```

Response: `200`

```json
{
  "dryRun": false,
  "applied": true,
  "rows": 2,
  "created": 2,
  "updated": 0,
  "unchanged": 0,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/inventory/part-analogues/csv`

```text
--efb9b390-07c7-4210-b990-e1bb56c7b9cf
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--efb9b390-07c7-4210-b990-e1bb56c7b9cf--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "474bb656a956864ab1c26877d32f08b7",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/part-analogues/{id}/remove`

**Typical: 204**

Request: `POST /api/v1/inventory/part-analogues/10/remove` with `If-Match: "2066"`

```json
{
  "reason": "A5A2356 pressure test failed"
}
```

Response: `204`, no body

**Error: 400**

Request: `POST /api/v1/inventory/part-analogues/10/remove` with `If-Match: "2066"`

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
  "detail": "Give a reason: removing or retyping a link changes future forecasts and is audited (ADR 0027).",
  "code": "Inventory.ReasonRequired",
  "traceId": "cc2b3fdcfcb9b65fb5a14d8dadc8de49"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/part-analogues/1/remove`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "f4f45e003d9cb76ba9f7549c1eaa72cf",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/parts`

**Typical: 201**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "P195C6B-1",
  "name": "Engine oil filter",
  "brandId": 2,
  "categoryId": 13,
  "uomId": 1,
  "weightKg": 0.45,
  "unitCost": 18.4,
  "isConditionBased": false,
  "manufacturerId": 2
}
```

Response: `201` with `Location: /api/v1/inventory/parts/11`, `ETag: "1711"`

```json
{
  "id": 11,
  "brandCode": "JD",
  "oemPartNumber": "P195C6B-1",
  "description": "Engine oil filter",
  "categoryName": "Engine oil filters",
  "unitOfMeasure": "PCS",
  "unitCost": 18.4,
  "brandId": 2,
  "categoryId": 13,
  "categoryCode": "OIL_FILTER",
  "uomId": 1,
  "weightKg": 0.45,
  "isConditionBased": false,
  "manufacturerId": 2,
  "manufacturerCode": "P195C6BM",
  "isArchived": false,
  "version": "1711"
}
```

**Error: 422**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "P6BE516-2",
  "name": "Engine oil filter",
  "brandId": 2,
  "categoryId": 13,
  "uomId": 1,
  "weightKg": 0.45,
  "unitCost": 18.4,
  "isConditionBased": false,
  "manufacturerId": 1
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Manufacturer 1 is archived and cannot be chosen",
  "code": "SS500",
  "traceId": "f5b22b14493293eb87cf8c779a6aad21"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "p195c6b-1",
  "name": "Engine oil filter",
  "brandId": 2,
  "categoryId": 13,
  "uomId": 1,
  "weightKg": 0.45,
  "unitCost": 18.4,
  "isConditionBased": false,
  "manufacturerId": null
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Another record already has this code.",
  "code": "Catalog.CodeTaken",
  "traceId": "473d1031a72136e95c89c7c32e9e593e"
}
```

## `POST /api/v1/inventory/parts/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/parts/14/archive` with `If-Match: "1757"`

Response: `200`

```json
{
  "id": 14,
  "brandCode": "JD",
  "oemPartNumber": "P3B0B63-4",
  "description": "Engine oil filter",
  "categoryName": "Engine oil filters",
  "unitOfMeasure": "PCS",
  "unitCost": 18.4,
  "brandId": 2,
  "categoryId": 13,
  "categoryCode": "OIL_FILTER",
  "uomId": 1,
  "weightKg": 0.45,
  "isConditionBased": false,
  "manufacturerId": null,
  "manufacturerCode": null,
  "isArchived": true,
  "version": "1762"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/parts/13/archive` with `If-Match: "1753"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "on hand 4 at KLP"
  ],
  "traceId": "97b0be1bb571f6716e3c2d5581b0f243"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/parts/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "0b7671de6c54624fefdd77d0748e4003",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/parts/{id}/restore`

**Error: 401**

Request: `POST /api/v1/inventory/parts/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3909f99f4c095ea44da178db23a6f216",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/sales`

**Typical: 201**

Request: `POST /api/v1/inventory/sales`

```json
{
  "warehouseId": 3,
  "partId": 3,
  "quantity": 3,
  "documentRef": "POS-CSE09DB2"
}
```

Response: `201`

```json
{
  "movementId": 26,
  "stock": {
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 3,
    "brandCode": "JD",
    "oemPartNumber": "CSE09DB2",
    "description": "Counter sale test part",
    "unitOfMeasure": "PCS",
    "onHand": 7.0,
    "reserved": 0.0,
    "available": 7.0,
    "safetyStock": 0.0,
    "maxStock": null,
    "inTransit": 0,
    "status": "ok",
    "lastMovementAt": "2026-12-10T16:07:49.217115+00:00"
  }
}
```

**Error: 409**

Request: `POST /api/v1/inventory/sales`

```json
{
  "warehouseId": 3,
  "partId": 2,
  "quantity": 11,
  "documentRef": "POS-3"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Insufficient stock of part 2 in warehouse 3: available 10.000, requested 11.000 (ISSUE_SALE)",
  "code": "SS200",
  "traceId": "738046a26d62cd4debbde09e8be562b0"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/sales`

```json
{
  "warehouseId": 3,
  "partId": 2,
  "quantity": 1,
  "documentRef": " "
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
    "DocumentRef": [
      "Enter the POS receipt or invoice number."
    ]
  },
  "code": "Validation",
  "traceId": "d58ddd5984158e05f0ea0ae93985f636"
}
```

## `POST /api/v1/inventory/stock-adjustments`

**Typical: 201**

Request: `POST /api/v1/inventory/stock-adjustments`

```json
{
  "warehouseId": 3,
  "partId": 9,
  "quantity": -1,
  "reasonId": 10,
  "note": null
}
```

Response: `201`

```json
{
  "movementId": 10,
  "stock": {
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 9,
    "brandCode": "JD",
    "oemPartNumber": "CT8998DB-P1",
    "description": "Catalogue test part",
    "unitOfMeasure": "PCS",
    "onHand": 4.0,
    "reserved": 0.0,
    "available": 4.0,
    "safetyStock": 0.0,
    "maxStock": null,
    "inTransit": 0,
    "status": "ok",
    "lastMovementAt": "2026-12-10T16:07:42.836094+00:00"
  }
}
```

**Error: 422**

Request: `POST /api/v1/inventory/stock-adjustments`

```json
{
  "warehouseId": 22,
  "partId": 32,
  "quantity": 1,
  "reasonId": 5,
  "note": "Parity"
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The warehouse ARDMCMPJ is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "5ea4c7b97aa251f75f2287d00b6c82b1"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/stock-adjustments`

```json
{
  "warehouseId": 3,
  "partId": 18,
  "quantity": -6,
  "reasonId": 3,
  "note": "Lost"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Insufficient stock of part 18 in warehouse 3: available 5.000, requested 6.000 (ADJUSTMENT_OUT)",
  "code": "SS200",
  "traceId": "895ffd49aef4511579460c265fc76e82"
}
```

## `POST /api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert`

**Typical: 200**

Request: `POST /api/v1/inventory/stock/3/17/levels/revert` with `If-Match: "1974"`

Response: `200`

```json
{
  "warehouseId": 3,
  "warehouseCode": "KLP",
  "partId": 17,
  "brandCode": "JD",
  "oemPartNumber": "SQDF121C-045",
  "description": "Stock test part",
  "unitOfMeasure": "PCS",
  "onHand": 12.0,
  "reserved": 0.0,
  "available": 12.0,
  "safetyStock": 2.0,
  "maxStock": null,
  "inTransit": 0,
  "status": "ok",
  "lastMovementAt": "2026-12-10T16:08:05.705392+00:00"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/stock/3/17/levels/revert` with `If-Match: "1966"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "348757ab7909c03552f66f85936d5cfe"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/stock/3/17/levels/revert`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Send the version of the stock levels you changed as If-Match (the ETag of the position).",
  "code": "Inventory.VersionRequired",
  "traceId": "e290eb68a420eb4b4212fd4b8dcaebea"
}
```

## `POST /api/v1/inventory/transfers`

**Typical: 201**

Request: `POST /api/v1/inventory/transfers`

```json
{
  "fromWarehouseId": 3,
  "toWarehouseId": 5,
  "isUrgent": true,
  "lines": [
    {
      "partId": 9,
      "quantity": 5
    }
  ]
}
```

Response: `201` with `Location: /api/v1/inventory/transfers/8`

```json
{
  "order": {
    "id": 8,
    "number": "TR-2026-000008",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "proposed",
    "isUrgent": true,
    "lineCount": 1,
    "totalQuantity": 5.0,
    "createdAt": "2026-12-10T16:07:57.40095+00:00",
    "updatedAt": "2026-12-10T16:07:57.40095+00:00"
  },
  "lines": [
    {
      "id": 9,
      "partId": 9,
      "brandCode": "JD",
      "oemPartNumber": "TQ97432D-003",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 5.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 4.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "e96fdb61-1447-4c6e-9f2a-24a0acd55eb5",
      "at": "2026-12-10T16:07:57.40095+00:00"
    }
  ],
  "cancelReason": null,
  "allowedActions": [
    "approve",
    "cancel"
  ]
}
```

**Error: 422**

Request: `POST /api/v1/inventory/transfers`

```json
{
  "fromWarehouseId": 10,
  "toWarehouseId": 11,
  "isUrgent": false,
  "lines": [
    {
      "partId": 1,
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
  "detail": "The transport route is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "64f7b54dd6131e97c8e11b104f8ed511"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/transfers`

```json
{
  "fromWarehouseId": 3,
  "toWarehouseId": 3,
  "isUrgent": false,
  "lines": [
    {
      "partId": 10,
      "quantity": 1
    }
  ]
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
    "Request.ToWarehouseId": [
      "The recipient hub must differ from the donor hub."
    ]
  },
  "code": "Validation",
  "traceId": "5cdaef221bd141dae65f9929ef2c9902"
}
```

## `POST /api/v1/inventory/transfers/{id}/approve`

**Typical: 200**

Request: `POST /api/v1/inventory/transfers/7/approve`

Response: `200`

```json
{
  "order": {
    "id": 7,
    "number": "TR-2026-000007",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "approved",
    "isUrgent": true,
    "lineCount": 1,
    "totalQuantity": 6.0,
    "createdAt": "2026-12-10T16:07:57.365316+00:00",
    "updatedAt": "2026-12-10T16:07:57.381173+00:00"
  },
  "lines": [
    {
      "id": 8,
      "partId": 9,
      "brandCode": "JD",
      "oemPartNumber": "TQ97432D-003",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 6.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 4.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "283a7b00-13ea-48e4-bab8-012d2ecba910",
      "at": "2026-12-10T16:07:57.365316+00:00"
    },
    {
      "step": "approved",
      "userId": "b2225980-5ec9-4717-8fa1-cacc5eab0b3e",
      "at": "2026-12-10T16:07:57.381173+00:00"
    }
  ],
  "cancelReason": null,
  "allowedActions": [
    "cancel"
  ]
}
```

**Error: 409**

Request: `POST /api/v1/inventory/transfers/8/approve`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Insufficient available stock of part 9 in warehouse 3: available 4.000, to reserve 5.000",
  "code": "SS200",
  "traceId": "32d7170bfd9404bc9cc9cf469acc5c8a"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/transfers/1/approve`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "Every part of the transfer must belong to one of your brands.",
  "code": "Inventory.OutOfBrandScope",
  "traceId": "3158b6129659fe299e60d7bc99e85561"
}
```

## `POST /api/v1/inventory/transfers/{id}/cancel`

**Typical: 200**

Request: `POST /api/v1/inventory/transfers/10/cancel`

```json
{
  "reason": "Not needed"
}
```

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "TR-2026-000010",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "cancelled",
    "isUrgent": false,
    "lineCount": 1,
    "totalQuantity": 1.0,
    "createdAt": "2026-12-10T16:07:59.689049+00:00",
    "updatedAt": "2026-12-10T16:07:59.707115+00:00"
  },
  "lines": [
    {
      "id": 11,
      "partId": 11,
      "brandCode": "JD",
      "oemPartNumber": "TQA9E98D-002",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 1.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 16.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "d94ed2c1-7e1e-46f1-8639-21b37ee41890",
      "at": "2026-12-10T16:07:59.689049+00:00"
    },
    {
      "step": "cancelled",
      "userId": null,
      "at": "2026-12-10T16:07:59.707115+00:00"
    }
  ],
  "cancelReason": "Not needed",
  "allowedActions": []
}
```

**Error: 403**

Request: `POST /api/v1/inventory/transfers/5/cancel`

```json
{
  "reason": "No"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "Every part of the transfer must belong to one of your brands.",
  "code": "Inventory.OutOfBrandScope",
  "traceId": "ac6000b221940621f0155d286756c6cc"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/transfers/1/cancel`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "579a1d2a37593007dbf4b050d1816546",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/transfers/{id}/dispatch`

**Typical: 200**

Request: `POST /api/v1/inventory/transfers/1/dispatch`

Response: `200`

```json
{
  "order": {
    "id": 1,
    "number": "TR-2026-000001",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "dispatched",
    "isUrgent": false,
    "lineCount": 1,
    "totalQuantity": 11.0,
    "createdAt": "2026-12-10T16:07:49.45747+00:00",
    "updatedAt": "2026-12-10T16:07:49.735614+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ8173EB-001",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 11.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 9.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "63cac8ab-14a7-4371-813e-8a779b57f3f0",
      "at": "2026-12-10T16:07:49.45747+00:00"
    },
    {
      "step": "approved",
      "userId": "878dc3ac-a5ab-4942-972d-e1d9ddfcec2e",
      "at": "2026-12-10T16:07:49.680293+00:00"
    },
    {
      "step": "dispatched",
      "userId": "e8e3fdaf-1a17-46ce-a087-99b96b222948",
      "at": "2026-12-10T16:07:49.735614+00:00"
    }
  ],
  "cancelReason": null,
  "allowedActions": []
}
```

**Error: 403**

Request: `POST /api/v1/inventory/transfers/3/dispatch`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "ebf549fd8732ccc3254e27d47858af4e",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/transfers/1/dispatch`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6c42b5854107cf68660314adef26f5e7",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/transfers/{id}/receive`

**Typical: 200**

Request: `POST /api/v1/inventory/transfers/1/receive`

Response: `200`

```json
{
  "order": {
    "id": 1,
    "number": "TR-2026-000001",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "received",
    "isUrgent": false,
    "lineCount": 1,
    "totalQuantity": 11.0,
    "createdAt": "2026-12-10T16:07:49.45747+00:00",
    "updatedAt": "2026-12-10T16:07:49.801317+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ8173EB-001",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 11.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 9.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "63cac8ab-14a7-4371-813e-8a779b57f3f0",
      "at": "2026-12-10T16:07:49.45747+00:00"
    },
    {
      "step": "approved",
      "userId": "878dc3ac-a5ab-4942-972d-e1d9ddfcec2e",
      "at": "2026-12-10T16:07:49.680293+00:00"
    },
    {
      "step": "dispatched",
      "userId": "e8e3fdaf-1a17-46ce-a087-99b96b222948",
      "at": "2026-12-10T16:07:49.735614+00:00"
    }
  ],
  "cancelReason": null,
  "allowedActions": []
}
```

**Error: 409**

Request: `POST /api/v1/inventory/transfers/3/receive`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A transfer order that is approved cannot be received.",
  "code": "SS300",
  "traceId": "4c997eead837882262e0c370452aa56a"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/transfers/1/receive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ee66d1de7805b67df4302cc1a6dd52e3",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouse-routes`

**Typical: 201**

Request: `POST /api/v1/inventory/warehouse-routes`

```json
{
  "fromWarehouseId": 10,
  "toWarehouseId": 11,
  "distanceKm": 120.5,
  "transitHours": 2.5,
  "transportCostEur": 75
}
```

Response: `201` with `Location: /api/v1/inventory/warehouse-routes/10/11`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RVDMEWR",
  "toWarehouseId": 11,
  "toCode": "RLDHGFM",
  "distanceKm": 120.5,
  "transitHours": 2.5,
  "transportCostEur": 75.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1608"
}
```

**Error: 422**

Request: `POST /api/v1/inventory/warehouse-routes`

```json
{
  "fromWarehouseId": 13,
  "toWarehouseId": 12,
  "distanceKm": 1,
  "transitHours": 1,
  "transportCostEur": 1
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The warehouse is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "200d8aa31c9fe8756bfa1acd76c5d92d"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/warehouse-routes`

```json
{
  "fromWarehouseId": 12,
  "toWarehouseId": 13,
  "distanceKm": 1,
  "transitHours": 1,
  "transportCostEur": 1
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A route between these warehouses in this direction already exists.",
  "code": "Inventory.RouteExists",
  "traceId": "859d11e3102dd900742b8ee6c160a4d7"
}
```

## `POST /api/v1/inventory/warehouse-routes/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/csv?dryRun=false`

```text
--23d443d6-57d0-4ebe-a933-baa7b4b2113c
Content-Disposition: form-data; name=file; filename=routes.csv; filename*=utf-8''routes.csv

from_code,to_code,distance_km,transit_hours,transport_cost_eur
RXICATN,RUJHRAP,50,2,30
RUJHRAP,RXICATN,50,2.5,30

--23d443d6-57d0-4ebe-a933-baa7b4b2113c--
```

Response: `200`

```json
{
  "dryRun": false,
  "applied": true,
  "rows": 2,
  "created": 2,
  "updated": 0,
  "unchanged": 0,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouse-routes/csv`

```text
--bae8d69f-5c35-4e87-8fa0-864e24acf070
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--bae8d69f-5c35-4e87-8fa0-864e24acf070--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "220b8469ab7cf62038ce71349883608d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouse-routes/{from}/{to}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/10/11/archive` with `If-Match: "1621"`

Response: `200`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RVDMEWR",
  "toWarehouseId": 11,
  "toCode": "RLDHGFM",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": true,
  "openTransfers": 0,
  "version": "1623"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/warehouse-routes/5/1/archive` with `If-Match: "817"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The route cannot be changed while it is in use: 10 open transfer(s) between these warehouses in this direction.",
  "code": "SS501",
  "traceId": "90f381e66b8aa0ba8d393585ef541b37"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouse-routes/1/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a9729c6cfe0c58dc19095696f95b8116",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouse-routes/{from}/{to}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/10/11/restore` with `If-Match: "1623"`

Response: `200`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RVDMEWR",
  "toWarehouseId": 11,
  "toCode": "RLDHGFM",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1625"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouse-routes/1/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "143142a16aa537fcb4e3391455fe9f2d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses`

**Typical: 201**

Request: `POST /api/v1/inventory/warehouses`

```json
{
  "code": "QEOAMVV",
  "name": "Hub QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9
}
```

Response: `201` with `Location: /api/v1/inventory/warehouses/8`, `ETag: "1457"`

```json
{
  "id": 8,
  "code": "QEOAMVV",
  "name": "Hub QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1457",
  "isActive": true
}
```

**Error: 403**

Request: `POST /api/v1/inventory/warehouses`

```json
{
  "code": "QHVODEY",
  "name": "Hub QHVODEY",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "9c98a7b4c10705c2e3c9ac77bb963eae",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouses`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "9d2cda58af35839cdd15249620dcf976",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/csv`

**Error: 401**

Request: `POST /api/v1/inventory/warehouses/csv`

```text
--fea7f3e7-860f-4aa6-b9bf-ab98bfa10e7b
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--fea7f3e7-860f-4aa6-b9bf-ab98bfa10e7b--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d335ac98a9f9e25f0323b476db8de120",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouses/8/archive` with `If-Match: "1474"`

Response: `200`

```json
{
  "id": 8,
  "code": "QEOAMVV",
  "name": "Renamed QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": true,
  "version": "1491",
  "isActive": false
}
```

**Error: 409**

Request: `POST /api/v1/inventory/warehouses/10/archive` with `If-Match: "1550"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "1 open service order(s)",
    "1 active machine(s) based here",
    "1 responsible employee(s); remove them first"
  ],
  "traceId": "7f05c313daf1b27b8a409c90b2acce8e"
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouses/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7920d45b0cb63a2c7de734e0091cb2b0",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouses/8/restore` with `If-Match: "1491"`

Response: `200`

```json
{
  "id": 8,
  "code": "QEOAMVV",
  "name": "Renamed QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1517",
  "isActive": true
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouses/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "be2c9f18e8d14dadffc6ea7713c25cb2",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/adjustment-reasons/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/adjustment-reasons/11` with `If-Match: "1678"`

```json
{
  "code": "CTC20CB9_HIST",
  "name": "Broken seal at receipt",
  "direction": "OUT",
  "requiresNote": false
}
```

Response: `200`

```json
{
  "id": 11,
  "code": "CTC20CB9_HIST",
  "name": "Broken seal at receipt",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1680"
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/adjustment-reasons/7` with `If-Match: "1648"`

```json
{
  "code": "CT86CD31_DAMP",
  "name": "Water damage in storage",
  "direction": "BOTH",
  "requiresNote": false
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The code is fixed after creation, because files and other systems refer to it. Only an administrator can change it.",
  "code": "Catalog.CodeFixed",
  "traceId": "9b218de278e46deb55b721d4bb3df164"
}
```

**Error: 409**

Request: `PUT /api/v1/inventory/adjustment-reasons/7` with `If-Match: "1646"`

```json
{
  "code": "CT86CD31_WET",
  "name": "Lost edit",
  "direction": "OUT",
  "requiresNote": false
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
  "traceId": "e52d6f9d7dc334f179eb0821a266bd38"
}
```

## `PUT /api/v1/inventory/brands/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/brands/9` with `If-Match: "2058"`

```json
{
  "code": "KA9EAA",
  "name": "Renamed brand",
  "countryCode": "DE"
}
```

Response: `200`

```json
{
  "id": 9,
  "code": "KA9EAA",
  "name": "Renamed brand",
  "countryCode": "DE",
  "isArchived": false,
  "version": "2078"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/brands/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "bb55ca41bb641d3b5dd320a48e655e7a",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/brands/{id}/responsibles`

**Typical: 200**

Request: `PUT /api/v1/inventory/brands/14/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "c8bab44c-cabc-450f-9e5e-57e013624dab",
      "role": "BRAND_MANAGER"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "c8bab44c-cabc-450f-9e5e-57e013624dab",
    "employeeCode": "E386224",
    "employeeName": "Test User",
    "employeeActive": true,
    "role": "BRAND_MANAGER",
    "roleName": "Brand manager",
    "grantsScope": true
  }
]
```

**Error: 422**

Request: `PUT /api/v1/inventory/brands/9/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "0765fab1-0e1f-4139-b5ad-f9c9e7178bc0",
      "role": "BRAND_MANAGER"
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
  "detail": "The brand is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "e98086a8d4c18ed104dec177ec09812e"
}
```

**Error: 403**

Request: `PUT /api/v1/inventory/brands/14/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "c8bab44c-cabc-450f-9e5e-57e013624dab",
      "role": "BRAND_MANAGER"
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
  "traceId": "bb983256ae23eb47a79d54d716709401",
  "code": "SS-AUTH-004"
}
```

## `PUT /api/v1/inventory/manufacturers/{id}`

**Error: 401**

Request: `PUT /api/v1/inventory/manufacturers/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "44a233c787ad46c010dd92974e566bd5",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/manufacturers/{id}/responsibles`

**Typical: 200**

Request: `PUT /api/v1/inventory/manufacturers/2/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "f537348f-a848-47ab-bea8-3350f2373420",
      "role": "account_manager"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "f537348f-a848-47ab-bea8-3350f2373420",
    "employeeCode": "E744497",
    "employeeName": "Test User",
    "employeeActive": true,
    "role": "ACCOUNT_MANAGER",
    "roleName": "Account manager",
    "grantsScope": false
  }
]
```

**Error: 400**

Request: `PUT /api/v1/inventory/manufacturers/1/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "ffb77b70-5597-41a8-92be-20b2b6950580",
      "role": "BRAND_MANAGER"
    }
  ]
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "An assignment role does not exist for this kind of record.",
  "code": "Inventory.UnknownAssignmentRole",
  "traceId": "6c69cfa2aa42ef3cd478b98b317cdbdb"
}
```

**Error: 403**

Request: `PUT /api/v1/inventory/manufacturers/1/responsibles`

```json
{
  "responsibles": []
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "caf0bf3638747c9c2c025a138fa632d3",
  "code": "SS-AUTH-004"
}
```

## `PUT /api/v1/inventory/part-analogues/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/part-analogues/10` with `If-Match: "2064"`

```json
{
  "linkType": "supersedes",
  "replacingPartId": 25,
  "scalingFactor": 1,
  "validFrom": "2026-12-10",
  "note": null,
  "reason": "A5A2356 catalogue says A replaces B"
}
```

Response: `200`

```json
{
  "id": 10,
  "partId": 25,
  "analoguePartId": 26,
  "linkType": "supersedes",
  "scalingFactor": 1.0,
  "validFrom": "2026-12-10",
  "note": null,
  "version": "2066"
}
```

**Error: 400**

Request: `PUT /api/v1/inventory/part-analogues/10` with `If-Match: "2064"`

```json
{
  "linkType": "supersedes",
  "replacingPartId": 25,
  "scalingFactor": 1,
  "validFrom": "2026-12-10",
  "note": null,
  "reason": " "
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Give a reason: removing or retyping a link changes future forecasts and is audited (ADR 0027).",
  "code": "Inventory.ReasonRequired",
  "traceId": "3bdea822102ef797617278d7e80bff34"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/part-analogues/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e7845f235244c2e21048aa2e2dc4606b",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/parts/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/parts/11` with `If-Match: "1711"`

```json
{
  "code": "P195C6B-1",
  "name": "Engine oil filter, long life",
  "brandId": 2,
  "categoryId": 13,
  "uomId": 1,
  "weightKg": 0.45,
  "unitCost": 18.4,
  "isConditionBased": false,
  "manufacturerId": null
}
```

Response: `200`

```json
{
  "id": 11,
  "brandCode": "JD",
  "oemPartNumber": "P195C6B-1",
  "description": "Engine oil filter, long life",
  "categoryName": "Engine oil filters",
  "unitOfMeasure": "PCS",
  "unitCost": 18.4,
  "brandId": 2,
  "categoryId": 13,
  "categoryCode": "OIL_FILTER",
  "uomId": 1,
  "weightKg": 0.45,
  "isConditionBased": false,
  "manufacturerId": null,
  "manufacturerCode": null,
  "isArchived": false,
  "version": "1728"
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/parts/11` with `If-Match: "1728"`

```json
{
  "code": "P195C6B-1",
  "name": "Engine oil filter",
  "brandId": 1,
  "categoryId": 13,
  "uomId": 1,
  "weightKg": 0.45,
  "unitCost": 18.4,
  "isConditionBased": false,
  "manufacturerId": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The brand is part of the part's key and cannot be changed; create a new part instead.",
  "code": "Inventory.PartBrandFixed",
  "traceId": "55bd60ece2a3ffcab26d906e2d01d3f7"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/parts/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "5f42a0c5e6baf747924dee0d77407c17",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/parts/{id}/responsibles`

**Typical: 200**

Request: `PUT /api/v1/inventory/parts/15/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "3b6f92a1-27f9-449a-9ae8-4d6ed9f7ea40",
      "role": "buyer"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "3b6f92a1-27f9-449a-9ae8-4d6ed9f7ea40",
    "employeeCode": "E613886",
    "employeeName": "Test User",
    "employeeActive": true,
    "role": "BUYER",
    "roleName": "Buyer",
    "grantsScope": false
  }
]
```

**Error: 403**

Request: `PUT /api/v1/inventory/parts/15/responsibles`

```json
{
  "responsibles": []
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "3220c6604a765e0d33167f0a4697a047",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/parts/1/responsibles`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "02355fa77cb4854d6e5126e8e6cf618d",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/stock/{warehouseId}/{partId}/levels`

**Typical: 200**

Request: `PUT /api/v1/inventory/stock/3/17/levels` with `If-Match: "1966"`

```json
{
  "safetyStock": 2,
  "maxStock": null
}
```

Response: `200`

```json
{
  "warehouseId": 3,
  "warehouseCode": "KLP",
  "partId": 17,
  "brandCode": "JD",
  "oemPartNumber": "SQDF121C-045",
  "description": "Stock test part",
  "unitOfMeasure": "PCS",
  "onHand": 12.0,
  "reserved": 0.0,
  "available": 12.0,
  "safetyStock": 2.0,
  "maxStock": null,
  "inTransit": 0,
  "status": "ok",
  "lastMovementAt": "2026-12-10T16:08:05.705392+00:00"
}
```

**Error: 409**

Request: `PUT /api/v1/inventory/stock/3/19/levels` with `If-Match: "1993"`

```json
{
  "safetyStock": 7,
  "maxStock": null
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
  "traceId": "d42905566fb629d2f90ea92fef29787d"
}
```

**Error: 400**

Request: `PUT /api/v1/inventory/stock/3/19/levels`

```json
{
  "safetyStock": 7,
  "maxStock": null
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Send the version of the stock levels you changed as If-Match (the ETag of the position).",
  "code": "Inventory.VersionRequired",
  "traceId": "1e4fa935211980591a1d35eb6090bf69"
}
```

## `PUT /api/v1/inventory/warehouse-routes/{from}/{to}`

**Typical: 200**

Request: `PUT /api/v1/inventory/warehouse-routes/10/11` with `If-Match: "1608"`

```json
{
  "distanceKm": 121,
  "transitHours": 3,
  "transportCostEur": 80
}
```

Response: `200`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RVDMEWR",
  "toWarehouseId": 11,
  "toCode": "RLDHGFM",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1621"
}
```

**Error: 409**

Request: `PUT /api/v1/inventory/warehouse-routes/5/1` with `If-Match: "817"`

```json
{
  "distanceKm": 136.0,
  "transitHours": 16.9,
  "transportCostEur": 34.43
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The route cannot be changed while it is in use: 10 open transfer(s) between these warehouses in this direction.",
  "code": "SS501",
  "traceId": "0a3b4dbd60c64381bbbbd3e89322e5d7"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/warehouse-routes/1/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1ec08870357e187ea86a88a73b3463a3",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/warehouses/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/warehouses/8` with `If-Match: "1457"`

```json
{
  "code": "QEOAMVV",
  "name": "Renamed QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9
}
```

Response: `200`

```json
{
  "id": 8,
  "code": "QEOAMVV",
  "name": "Renamed QEOAMVV",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1474",
  "isActive": true
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/warehouses/9` with `If-Match: "1543"`

```json
{
  "code": "ZZZZZ",
  "name": "Hub QYXRNMK",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9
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
  "traceId": "359f0af2fe30ead817dfe16252245fd2"
}
```

**Error: 401**

Request: `PUT /api/v1/inventory/warehouses/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "59b61ba4b00f0ebb9f8e02683fd267fa",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/warehouses/{id}/responsibles`

**Typical: 200**

Request: `PUT /api/v1/inventory/warehouses/3/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "354e611b-95a2-4105-b1d8-1aac7eae30c5",
      "role": "KEEPER"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "354e611b-95a2-4105-b1d8-1aac7eae30c5",
    "employeeCode": "E871256",
    "employeeName": "Test User",
    "employeeActive": true,
    "role": "KEEPER",
    "roleName": "Keeper",
    "grantsScope": true
  }
]
```

**Error: 422**

Request: `PUT /api/v1/inventory/warehouses/3/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "59fa1799-3f1c-4d14-bd24-42c3e8feedd8",
      "role": "KEEPER"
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
  "detail": "An employee does not exist or has left the company.",
  "code": "Inventory.UnknownEmployee",
  "traceId": "7cafd6dc4b857e6de3db685ba696687a"
}
```

**Error: 404**

Request: `PUT /api/v1/inventory/warehouses/999/responsibles`

```json
{
  "responsibles": []
}
```

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The brand, warehouse, manufacturer or part does not exist.",
  "code": "Inventory.RecordNotFound",
  "traceId": "9d199345b0f76cb198acbed86a639ddc"
}
```
