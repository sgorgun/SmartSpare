# Examples: inventory

Real exchanges of the `inventory` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/inventory.md).

## `GET /api/v1/inventory/adjustment-reasons`

**Typical: 200**

Request: `GET /api/v1/inventory/adjustment-reasons?search=CV0F08DB&pageSize=100`

Response: `200`

```json
{
  "items": [
    {
      "id": 7,
      "code": "CV0F08DB_OLD",
      "name": "Old",
      "direction": "OUT",
      "requiresNote": false,
      "isArchived": false,
      "version": "2356"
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
  "traceId": "2673d3f30e4baa094f2fddccb962ee9b",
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
  "traceId": "3b9e4b89902071bc1dda38f52311e8fb",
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
  "traceId": "5eda612e1203071f6098ea84fbb5e1ef",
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
  "traceId": "66beda5579620fff7a671e9991d37be0",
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
  "traceId": "efc2b2382f980db04016543e515f964e",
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
      "at": "2026-12-10T16:57:10.060605+00:00",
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
  "traceId": "02ca4a31b88c298a5aba3c18ba2e274e"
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
  "traceId": "55f67efe1e9f99e58e219ef292784d70",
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
  "traceId": "67ed385f1d792d578b333791ecaeb058",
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
  "traceId": "7a4bb33fe90559c669199bb2085ae7c3",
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
  "traceId": "de13c58ac97191d18d21d5652589c469",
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
  "traceId": "c97cef0f76bcec20eacfe3530306bb7e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/brands/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/brands/lookup?search=CLAAS`

Response: `200`

```json
[
  {
    "id": 1,
    "code": "CLAAS",
    "name": "Claas",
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
  "traceId": "da7cec09a2deb8b5a533aa2a3cda24a8",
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
  "traceId": "db320e8d1f18cf99f90b745077a2ce27",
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
  "traceId": "9cc5aaacbcc57f5cffaf6c0dac67eaeb",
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
  "traceId": "60dbfc49fe3c7f0798c3be23a60739c0",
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
  "traceId": "ab393467d18d0cc2364c89dbf91e00f0",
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
    "occurredAt": "2026-12-03T16:57:12.903655+00:00",
    "warehouseCode": "KLP",
    "partId": 1,
    "oemPartNumber": "EX216F74",
    "description": "Exceptional demand test part",
    "quantity": 100.0,
    "reason": "One-off export order",
    "detectionMethod": "manual",
    "flaggedAt": "2026-12-10T16:57:14.098979+00:00"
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
  "traceId": "4c03d6f97e406bca658ec51c993fe17e",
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
    "occurredAt": "2026-12-03T16:57:12.903655+00:00",
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 1,
    "oemPartNumber": "EX216F74",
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
  "traceId": "270e621eee6bace6651ac5944c270c20",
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
      "uploadedAt": "2026-12-10T16:57:19.937425+00:00",
      "processedAt": "2026-12-10T16:57:19.937425+00:00",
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
      "uploadedAt": "2026-12-10T16:57:19.937425+00:00",
      "processedAt": "2026-12-10T16:57:19.937425+00:00",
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
      "uploadedAt": "2026-12-10T16:57:19.937425+00:00",
      "processedAt": "2026-12-10T16:57:19.937425+00:00",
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
  "traceId": "512c7f29d86467381744e1a5babbee4b",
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
  "traceId": "963354af8a8c4dae893abc3f089aa9d6",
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
  "traceId": "37476e056ee75e41daf3170ab47671e7",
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
    "uploadedAt": "2026-12-10T16:57:19.937425+00:00",
    "processedAt": "2026-12-10T16:57:19.937425+00:00",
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
  "traceId": "b88b1ab79b37a02a13775376aa624e80",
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
  "totalCount": 4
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
  "traceId": "382aca619500261ae4d5aa35798035f6",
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
  "traceId": "3d6840032a1103477954af2d91ba42a3",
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
  "traceId": "460dfd8baa65d64c0c5c7961eb2d40fb",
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
  "traceId": "bd0d0b1df2aeae5e391abdca57edb74b",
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
  "traceId": "0fad5c478f1a300606888dd1157e211e",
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
      "at": "2026-12-10T16:57:28.726731+00:00",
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
  "traceId": "02b730679a919b6f10df738b38ff8683",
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
  "traceId": "f0cfa0a970dab6ebe53f8ee4056131db",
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
      "occurredAt": "2026-12-10T16:57:28.068259+00:00",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 18,
      "oemPartNumber": "SQ81FDDF-050",
      "movementType": "OPENING_BALANCE",
      "quantity": 3.0,
      "document": null,
      "note": "Test stock"
    },
    {
      "id": 21,
      "occurredAt": "2026-12-10T16:57:28.061072+00:00",
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 18,
      "oemPartNumber": "SQ81FDDF-050",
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
  "traceId": "2dd808b2ac0fc34d0d4108aeb5cdc5df"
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
  "traceId": "37b185b7e18c724aa4cdb4be1f9be962",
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
  "traceId": "e24b75851b0ffd6823683741e57cd03d",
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
  "traceId": "b6b22ba698f5a2d4b8c70dc713a7a77d",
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
  "traceId": "f6b2c8d80a2cf0fb72cd2fc8a536bc10",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/parts`

**Typical: 200**

Request: `GET /api/v1/inventory/parts?search=ZQB66496-200`

Response: `200`

```json
{
  "items": [
    {
      "id": 2,
      "brandCode": "JD",
      "oemPartNumber": "ZQB66496-200",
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
      "version": "1728"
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
  "traceId": "92c6c700afb270cd07220a008db34e6b"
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
  "traceId": "acc33ac5ad2acb9949d560d476f8ce2d",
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
    "code": "KECB423A-REP",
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
  "traceId": "d17f87eadd0c9f59abcf7f878925a885",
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
  "oemPartNumber": "ZQE4D24A-300",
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
  "traceId": "5fa37cd60d7bf29ad39f460ed1fab2cf"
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
  "traceId": "7f25a8956bef51fddc0b6088fe152d9e",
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
    "oemPartNumber": "AF78A1F-22",
    "description": "Analogue test part",
    "isArchived": false
  },
  "links": [],
  "group": [
    {
      "id": 10,
      "brandCode": "JD",
      "oemPartNumber": "AF78A1F-22",
      "description": "Analogue test part",
      "isArchived": false
    }
  ],
  "chain": [
    {
      "id": 10,
      "brandCode": "JD",
      "oemPartNumber": "AF78A1F-22",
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
  "traceId": "a94adcf654e41172c2f01d99387466eb",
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
  "traceId": "bbdf69624d9cdfa9f5e239b7050018c1",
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
      "at": "2026-12-10T16:57:20.079775+00:00",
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
  "traceId": "9077d8a01b4f0225ecf898046980407a",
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
  "traceId": "727ca0133af0c02d387ea98c42135742",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/stock`

**Typical: 200**

Request: `GET /api/v1/inventory/stock?search=SQE1CE18&status=belowSafety`

Response: `200`

```json
{
  "items": [
    {
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "partId": 13,
      "brandCode": "JD",
      "oemPartNumber": "SQE1CE18-002",
      "description": "Stock test part",
      "unitOfMeasure": "PCS",
      "onHand": 3.0,
      "reserved": 0.0,
      "available": 3.0,
      "safetyStock": 5.0,
      "maxStock": null,
      "inTransit": 0,
      "status": "belowSafety",
      "lastMovementAt": "2026-12-10T16:57:20.178731+00:00"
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
  "traceId": "21407d2188a8bba7301d0032c639adbe"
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
  "traceId": "04f8747f13651ca339b035f9ef04fa93",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/stock/{warehouseId}/{partId}`

**Typical: 200**

Request: `GET /api/v1/inventory/stock/3/30`

Response: `200` with `ETag: "1982"`

```json
{
  "stock": {
    "warehouseId": 3,
    "warehouseCode": "KLP",
    "partId": 30,
    "brandCode": "JD",
    "oemPartNumber": "ARD8AB1F-ACTIVE",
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
  "version": "1982",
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
  "traceId": "3cce4d45c47692c8a0b4b49a6576b700"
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
  "traceId": "2c32ca145ec0c1d7d068594a812593b3",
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
      "createdAt": "2026-12-10T16:57:11.058962+00:00",
      "updatedAt": "2026-12-10T16:57:11.058962+00:00"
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
  "traceId": "0c0765506ad9b2db1cc0b8f364fef1e4"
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
  "traceId": "f79dff9bb4bd6ee60d456bea908db852",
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
    "createdAt": "2026-12-10T16:57:09.560783+00:00",
    "updatedAt": "2026-12-10T16:57:09.560783+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ553130-001",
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
      "userId": "79b71c02-75b2-478f-aa87-fd2d93f720bf",
      "at": "2026-12-10T16:57:09.560783+00:00"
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
  "traceId": "9e2ba48980393570e08e518c0597b5da"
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
  "traceId": "4d904e358bdbe1b7f96fb460d36d2794",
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
  "traceId": "e7db6cd02808283417b56c91aa2415fc",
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
  "traceId": "2d61b6cfa48045fed0fbf9a858421e3e",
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
  "traceId": "7ebf80be7bc50be6017db935fee7bb68",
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
  "traceId": "bb212691e2a2dc3616ef3a1813cd2b59",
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
  "traceId": "42ec3ab5bf302505e02e97bc6760babd",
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
  "traceId": "26bff798f6865a0eeb0c37ce3738880a",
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
  "traceId": "e00bb7e8a691cc51a86b4372d894c937",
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
  "traceId": "b165bdaf7874e5bb25f1ca2689cd5470",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/inventory/warehouses/lookup`

**Typical: 200**

Request: `GET /api/v1/inventory/warehouses/lookup?search=PNV`

Response: `200`

```json
[
  {
    "id": 5,
    "code": "PNV",
    "name": "Panevėžys Regional Depot",
    "detail": "Panevėžys"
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
  "traceId": "36706d3d49e338aa0554babbe2178b4f",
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
  "traceId": "e8f7c36df03de166e422c2b9a2394d72",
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
  "traceId": "7276e51566f20b09fca0e5c9a27418a2",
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
  "traceId": "830cb9120adfdfe28196de909cadb896",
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
    "fromCode": "RWLLXSY",
    "toWarehouseId": 11,
    "toCode": "RCMOSOG",
    "distanceKm": 120.5,
    "transitHours": 2.5,
    "transportCostEur": 75.0,
    "isArchived": false,
    "openTransfers": 0,
    "version": "1605"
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
  "traceId": "7c02e9eb3563ddb81370c28052daba85",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/adjustment-reasons`

**Typical: 201**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CT8FE0CF_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false
}
```

Response: `201` with `Location: /api/v1/inventory/adjustment-reasons/10`, `ETag: "1674"`

```json
{
  "id": 10,
  "code": "CT8FE0CF_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1674"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CTBF0C3A_SCRAP",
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
  "traceId": "dfdeee6bde411b6ec6b2a3895c7346a3"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/adjustment-reasons`

```json
{
  "code": "CTBF0C3A_X",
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
  "traceId": "3a2fbcd026a3f8b25cae2f8b763821c4"
}
```

## `POST /api/v1/inventory/adjustment-reasons/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/csv?dryRun=false`

```text
--265ae33c-68e9-4842-b5e7-f4495cf963a4
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name,direction,requires_note
CV0F08DB_OLD,Old,out,false

--265ae33c-68e9-4842-b5e7-f4495cf963a4--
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
--10d687a0-2f5c-48c7-be6f-7da6eb08f4ee
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name
A,B

--10d687a0-2f5c-48c7-be6f-7da6eb08f4ee--
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "The header must name exactly these columns: code, name, direction, requires_note. Missing: direction, requires_note.",
  "code": "MasterData.CsvHeader",
  "traceId": "26fb2b5e1841ef37cb28c62be544bf0a"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/adjustment-reasons/csv?dryRun=false`

```text
--70bcfef6-d212-4d79-a493-cac3ed1db79d
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=reasons.csv; filename*=utf-8''reasons.csv

code,name,direction,requires_note
CVE1758F_Z,Z,in,false

--70bcfef6-d212-4d79-a493-cac3ed1db79d--
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "7ab9160efa2bd80c3e3f43232800da6b",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/inventory/adjustment-reasons/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/7/archive` with `If-Match: "2356"`

Response: `200`

```json
{
  "id": 7,
  "code": "CV0F08DB_OLD",
  "name": "Old",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": true,
  "version": "2360"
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
  "traceId": "4121ebc435cfa705529db4a669052d72",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/adjustment-reasons/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/adjustment-reasons/10/restore` with `If-Match: "1678"`

Response: `200`

```json
{
  "id": 10,
  "code": "CT8FE0CF_THEFT",
  "name": "Theft",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1680"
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
  "traceId": "93a03b81ccc7992dc570ac7730637abe",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands`

**Typical: 201**

Request: `POST /api/v1/inventory/brands`

```json
{
  "code": "KB82Ca",
  "name": "New brand",
  "countryCode": "de"
}
```

Response: `201` with `Location: /api/v1/inventory/brands/9`, `ETag: "2070"`

```json
{
  "id": 9,
  "code": "KB82CA",
  "name": "New brand",
  "countryCode": "DE",
  "isArchived": false,
  "version": "2070"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/brands`

```json
{
  "code": "KD02Ak",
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
  "traceId": "5e58528e4c82d570df52d5af4fdcb2ee",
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
  "traceId": "05709550ae6093fbd492aaabd485ee92",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/brands/csv?dryRun=false`

```text
--e7c1cb44-1c18-439a-b2a1-fbba7a4fb4db
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=brands.csv; filename*=utf-8''brands.csv

code,name,country_code
KF986C1,Imported one,DE
KF986C2,Imported two,IT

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
--6cea5acd-e49a-4ae4-ae1d-dd68a77cf9f9
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--6cea5acd-e49a-4ae4-ae1d-dd68a77cf9f9--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "df073d5b6437b2891612b6ed22561da9",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/brands/16/archive` with `If-Match: "2190"`

Response: `200`

```json
{
  "id": 16,
  "code": "K916BF",
  "name": "Brand K916BF",
  "countryCode": "DE",
  "isArchived": true,
  "version": "2219"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/brands/15/archive` with `If-Match: "2182"`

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
  "traceId": "49ed5b08c8ee84007e847e1c5167f7ac"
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
  "traceId": "b025459f5d52abaffa4ca56ec3996f0d",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/brands/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/brands/9/restore` with `If-Match: "2643"`

Response: `200`

```json
{
  "id": 9,
  "code": "XJDEUTG",
  "name": "Example brand JDEUTG",
  "countryCode": "DE",
  "isArchived": false,
  "version": "2646"
}
```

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
  "traceId": "be47c29cdaecdc011207c8a7000e6890",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/exceptional-demand/flag`

**Typical: 204**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:57:12.903655+00:00",
  "reason": "One-off export order"
}
```

Response: `204`, no body

**Error: 409**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:57:12.903655+00:00",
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
  "traceId": "d853bd3120e17677c890d317c794f104"
}
```

**Error: 403**

Request: `POST /api/v1/inventory/exceptional-demand/flag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:57:12.903655+00:00",
  "reason": "One-off export order"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "705d3a0a1cf270040bb102c023614d65",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/inventory/exceptional-demand/unflag`

**Typical: 204**

Request: `POST /api/v1/inventory/exceptional-demand/unflag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:57:12.903655+00:00",
  "reason": "Regular customer order"
}
```

Response: `204`, no body

**Error: 404**

Request: `POST /api/v1/inventory/exceptional-demand/unflag`

```json
{
  "movementId": 2,
  "occurredAt": "2026-12-03T16:57:12.903655+00:00",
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
  "traceId": "c8a914ac07698670d767b072dd267b80"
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
  "traceId": "f4f5483356821829f1cd97f9842912a3",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/imports`

**Typical: 201**

Request: `POST /api/v1/inventory/imports`

```text
--af146ba6-3d31-42a2-ae73-100122d683ae
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

partCatalog
--af146ba6-3d31-42a2-ae73-100122d683ae
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IMB90D77.csv; filename*=utf-8''IMB90D77.csv
…
```

Response: `201` with `Location: /api/v1/inventory/imports/9`

```json
{
  "batch": {
    "id": 9,
    "source": "partCatalog",
    "fileName": "IMB90D77.csv",
    "status": "loaded",
    "totalRows": 1,
    "validRows": 1,
    "errorRows": 0,
    "loadedRows": 1,
    "uploadedBy": "019fb453-ec82-43bb-9234-81ab10c16544",
    "uploadedAt": "2026-12-10T16:57:12.292774+00:00",
    "processedAt": "2026-12-10T16:57:12.292774+00:00",
    "message": "1 rows: 1 loaded/updated, 0 invalid, 0 duplicates skipped"
  },
  "errors": [],
  "errorCount": 0
}
```

**Error: 409**

Request: `POST /api/v1/inventory/imports`

```text
--c2b80a4f-ae02-4267-a4ef-b155e10d731e
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

demandHistory
--c2b80a4f-ae02-4267-a4ef-b155e10d731e
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IMB90D77.csv; filename*=utf-8''IMB90D77.csv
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
  "traceId": "b3564f5436a4b5993a2f237d0abf189b"
}
```

**Error: 400**

Request: `POST /api/v1/inventory/imports`

```text
--733bbe5a-4a76-4687-bf91-40d1cf6c566c
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=source

partCatalog
--733bbe5a-4a76-4687-bf91-40d1cf6c566c
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=IM2E8212.csv; filename*=utf-8''IM2E8212.csv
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
  "traceId": "8bbb02b9066cfacecc9fcb98800a352e"
}
```

## `POST /api/v1/inventory/manufacturers`

**Typical: 201**

Request: `POST /api/v1/inventory/manufacturers`

```json
{
  "code": "PCEAE8AA",
  "name": "Maker A",
  "countryCode": "DE",
  "website": null
}
```

Response: `201` with `Location: /api/v1/inventory/manufacturers/1`, `ETag: "1711"`

```json
{
  "id": 1,
  "code": "PCEAE8AA",
  "name": "Maker A",
  "countryCode": "DE",
  "website": null,
  "isArchived": false,
  "version": "1711"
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
  "traceId": "82e3acdbe4d2eca61f3d13cf69a6ab39",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/manufacturers/csv?dryRun=true`

```text
--4573bc57-6234-4d3d-afef-826680a5855d
Content-Disposition: form-data; name=file; filename=export.csv; filename*=utf-8''export.csv

﻿code,name,country_code,website
BOSCH,Robert Bosch,DE,https://www.bosch.com
DONALDSON,Donaldson,US,https://www.donaldson.com
MANN,MANN+HUMMEL,DE,https://www.mann-hummel.com

…
```

Response: `200`

```json
{
  "dryRun": true,
  "applied": false,
  "rows": 3,
  "created": 0,
  "updated": 0,
  "unchanged": 3,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/inventory/manufacturers/csv`

```text
--ec2fbb1a-82d2-4990-91ea-7b95bbc1beb0
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--ec2fbb1a-82d2-4990-91ea-7b95bbc1beb0--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "53258678db22f868a328c75949c1af41",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/manufacturers/4/archive` with `If-Match: "2651"`

Response: `200`

```json
{
  "id": 4,
  "code": "M_JDEUTG",
  "name": "Example maker JDEUTG GmbH",
  "countryCode": "DE",
  "website": null,
  "isArchived": true,
  "version": "2653"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/manufacturers/1/archive` with `If-Match: "2159"`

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
  "traceId": "b929ddb0dede3640f6eec965189c1655"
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
  "traceId": "29853d1398e0396cac4d4fd93d9fcdce",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/manufacturers/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/manufacturers/4/restore` with `If-Match: "2653"`

Response: `200`

```json
{
  "id": 4,
  "code": "M_JDEUTG",
  "name": "Example maker JDEUTG GmbH",
  "countryCode": "DE",
  "website": null,
  "isArchived": false,
  "version": "2655"
}
```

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
  "traceId": "ffab6b7f0bf313c1d758a9acc106fa8f",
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
  "version": "2007"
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
  "traceId": "030200b690bca91e474daee52a461dad"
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
  "traceId": "7644dd75753188fcbac32accb78852a3",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/part-analogues/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/part-analogues/csv?dryRun=false`

```text
--bf0f7d44-faea-4cae-a35f-9e373a63d04d
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=analogues.csv; filename*=utf-8''analogues.csv

brand_code,oem_part_number,analogue_brand_code,analogue_oem_part_number,link_type,scaling_factor,valid_from,note
JD,A917741-30,JD,A917741-31,interchangeable,1,2026-11-01,OEM and aftermarket
JD,A917741-32,JD,A917741-30,supersedes,1.2,2026-11-15,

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
--c7a56eb3-504c-4dc2-8745-1396d726357c
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--c7a56eb3-504c-4dc2-8745-1396d726357c--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e8102d4c8b27d352d975ce31d71e9b72",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/part-analogues/{id}/remove`

**Typical: 204**

Request: `POST /api/v1/inventory/part-analogues/10/remove` with `If-Match: "2075"`

```json
{
  "reason": "A16A5CF pressure test failed"
}
```

Response: `204`, no body

**Error: 400**

Request: `POST /api/v1/inventory/part-analogues/10/remove` with `If-Match: "2075"`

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
  "traceId": "8844567d86f6b173f23f9b966140aa0a"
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
  "traceId": "eca63b5fb66ec7951d527bd99cc8ec87",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/parts`

**Typical: 201**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "P95853F-1",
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

Response: `201` with `Location: /api/v1/inventory/parts/11`, `ETag: "1724"`

```json
{
  "id": 11,
  "brandCode": "JD",
  "oemPartNumber": "P95853F-1",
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
  "manufacturerCode": "P95853FM",
  "isArchived": false,
  "version": "1724"
}
```

**Error: 422**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "PCEAE8A-2",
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
  "traceId": "75ea22a3c8994283f68272e183ff81d0"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/parts`

```json
{
  "code": "p95853f-1",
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
  "traceId": "8bd9aebcd1f85f1277cbd010da09a046"
}
```

## `POST /api/v1/inventory/parts/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/parts/233/archive` with `If-Match: "2657"`

Response: `200`

```json
{
  "id": 233,
  "brandCode": "XJDEUTG",
  "oemPartNumber": "EX-JDEUTG",
  "description": "Example part JDEUTG",
  "categoryName": "Air filters",
  "unitOfMeasure": "KG",
  "unitCost": 12.5,
  "brandId": 9,
  "categoryId": 10,
  "categoryCode": "AIR_FILTER",
  "uomId": 4,
  "weightKg": null,
  "isConditionBased": false,
  "manufacturerId": null,
  "manufacturerCode": null,
  "isArchived": true,
  "version": "2660"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/parts/13/archive` with `If-Match: "1774"`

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
  "traceId": "d778ef8e68d222319c993948e38240d9"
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
  "traceId": "68519699f7b3aa1a2babfc74b0f44d61",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/parts/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/parts/233/restore` with `If-Match: "2660"`

Response: `200`

```json
{
  "id": 233,
  "brandCode": "XJDEUTG",
  "oemPartNumber": "EX-JDEUTG",
  "description": "Example part JDEUTG",
  "categoryName": "Air filters",
  "unitOfMeasure": "KG",
  "unitCost": 12.5,
  "brandId": 9,
  "categoryId": 10,
  "categoryCode": "AIR_FILTER",
  "uomId": 4,
  "weightKg": null,
  "isConditionBased": false,
  "manufacturerId": null,
  "manufacturerCode": null,
  "isArchived": false,
  "version": "2663"
}
```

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
  "traceId": "f50a01395f0de2542325e576855ad20b",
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
  "documentRef": "POS-CS550249"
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
    "oemPartNumber": "CS550249",
    "description": "Counter sale test part",
    "unitOfMeasure": "PCS",
    "onHand": 7.0,
    "reserved": 0.0,
    "available": 7.0,
    "safetyStock": 0.0,
    "maxStock": null,
    "inTransit": 0,
    "status": "ok",
    "lastMovementAt": "2026-12-10T16:57:25.99223+00:00"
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
  "traceId": "60bd04eaf473f3676ebed27bb3ad8409"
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
  "traceId": "01acf870af6f5bde8abf1d07fedd4e86"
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
    "oemPartNumber": "CT8FE0CF-P1",
    "description": "Catalogue test part",
    "unitOfMeasure": "PCS",
    "onHand": 4.0,
    "reserved": 0.0,
    "available": 4.0,
    "safetyStock": 0.0,
    "maxStock": null,
    "inTransit": 0,
    "status": "ok",
    "lastMovementAt": "2026-12-10T16:57:02.806487+00:00"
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
  "detail": "The warehouse ARKGHLPK is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "510957ff32842e3fe935d975a4308352"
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
  "traceId": "db7843ca2841418952d467e870221db5"
}
```

## `POST /api/v1/inventory/stock/{warehouseId}/{partId}/levels/revert`

**Typical: 200**

Request: `POST /api/v1/inventory/stock/3/17/levels/revert` with `If-Match: "1985"`

Response: `200`

```json
{
  "warehouseId": 3,
  "warehouseCode": "KLP",
  "partId": 17,
  "brandCode": "JD",
  "oemPartNumber": "SQC63C47-045",
  "description": "Stock test part",
  "unitOfMeasure": "PCS",
  "onHand": 12.0,
  "reserved": 0.0,
  "available": 12.0,
  "safetyStock": 2.0,
  "maxStock": null,
  "inTransit": 0,
  "status": "ok",
  "lastMovementAt": "2026-12-10T16:57:26.609831+00:00"
}
```

**Error: 409**

Request: `POST /api/v1/inventory/stock/3/17/levels/revert` with `If-Match: "1977"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "93f956da778d11b416aeacc74f6c90b1"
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
  "traceId": "2bf2ead8a63396bc1e74d9c443543c00"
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
    "createdAt": "2026-12-10T16:57:17.761386+00:00",
    "updatedAt": "2026-12-10T16:57:17.761386+00:00"
  },
  "lines": [
    {
      "id": 9,
      "partId": 9,
      "brandCode": "JD",
      "oemPartNumber": "TQ360F36-003",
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
      "userId": "624b797d-0655-4197-b7cf-f09505fdb43b",
      "at": "2026-12-10T16:57:17.761386+00:00"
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
  "traceId": "284515b76aa50a2a588f00e70c196fd5"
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
  "traceId": "7e4acc009bf6b7b3f23ff50c407d784d"
}
```

## `POST /api/v1/inventory/transfers/{id}/approve`

**Typical: 200**

Request: `POST /api/v1/inventory/transfers/4/approve`

Response: `200`

```json
{
  "order": {
    "id": 4,
    "number": "TR-2026-000004",
    "fromWarehouseId": 3,
    "fromWarehouseCode": "KLP",
    "toWarehouseId": 5,
    "toWarehouseCode": "PNV",
    "status": "approved",
    "isUrgent": false,
    "lineCount": 1,
    "totalQuantity": 1.0,
    "createdAt": "2026-12-10T16:57:16.332892+00:00",
    "updatedAt": "2026-12-10T16:57:16.40617+00:00"
  },
  "lines": [
    {
      "id": 4,
      "partId": 7,
      "brandCode": "JD",
      "oemPartNumber": "TQ149017-004",
      "description": "Transfer test part",
      "unitOfMeasure": "PCS",
      "quantity": 1.0,
      "proposedQty": null,
      "overrideReason": null,
      "donorAvailable": 19.0
    }
  ],
  "timeline": [
    {
      "step": "requested",
      "userId": "8b7ede58-3a12-4e8f-ad75-40efe87249b6",
      "at": "2026-12-10T16:57:16.332892+00:00"
    },
    {
      "step": "approved",
      "userId": "ad5df376-cbca-4d02-bd82-9da7a1913619",
      "at": "2026-12-10T16:57:16.40617+00:00"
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
  "traceId": "202e732921b374294ef92345082af2e7"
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
  "traceId": "f36d926ce7327ecfdc5c1a275855a2f1"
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
    "createdAt": "2026-12-10T16:57:20.115224+00:00",
    "updatedAt": "2026-12-10T16:57:20.139308+00:00"
  },
  "lines": [
    {
      "id": 11,
      "partId": 11,
      "brandCode": "JD",
      "oemPartNumber": "TQE7BA7B-002",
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
      "userId": "ce1a74eb-3098-4a56-8a6c-8ed43e74ea1c",
      "at": "2026-12-10T16:57:20.115224+00:00"
    },
    {
      "step": "cancelled",
      "userId": null,
      "at": "2026-12-10T16:57:20.139308+00:00"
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
  "traceId": "67958ae5d1cc0c5c7036b33e0a0373a8"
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
  "traceId": "b1472dd793062db426ea2988e474c993",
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
    "createdAt": "2026-12-10T16:57:09.560783+00:00",
    "updatedAt": "2026-12-10T16:57:09.863222+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ553130-001",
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
      "userId": "79b71c02-75b2-478f-aa87-fd2d93f720bf",
      "at": "2026-12-10T16:57:09.560783+00:00"
    },
    {
      "step": "approved",
      "userId": "dec283d0-4205-4dc6-915a-c8e62979dbf1",
      "at": "2026-12-10T16:57:09.810649+00:00"
    },
    {
      "step": "dispatched",
      "userId": "803d0188-5e45-4940-ada8-3bfb30d121af",
      "at": "2026-12-10T16:57:09.863222+00:00"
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
  "traceId": "015eff88d2793842979cc98dd2533b1f",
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
  "traceId": "fd1af564b6d51a5549e2401aa0b33103",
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
    "createdAt": "2026-12-10T16:57:09.560783+00:00",
    "updatedAt": "2026-12-10T16:57:09.891424+00:00"
  },
  "lines": [
    {
      "id": 1,
      "partId": 1,
      "brandCode": "JD",
      "oemPartNumber": "TQ553130-001",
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
      "userId": "79b71c02-75b2-478f-aa87-fd2d93f720bf",
      "at": "2026-12-10T16:57:09.560783+00:00"
    },
    {
      "step": "approved",
      "userId": "dec283d0-4205-4dc6-915a-c8e62979dbf1",
      "at": "2026-12-10T16:57:09.810649+00:00"
    },
    {
      "step": "dispatched",
      "userId": "803d0188-5e45-4940-ada8-3bfb30d121af",
      "at": "2026-12-10T16:57:09.863222+00:00"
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
  "traceId": "8971bbfb46b55372d51fd598698be4ff"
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
  "traceId": "260ef96d054ba9f18b2181b5b72bcee8",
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
  "fromCode": "RWLLXSY",
  "toWarehouseId": 11,
  "toCode": "RCMOSOG",
  "distanceKm": 120.5,
  "transitHours": 2.5,
  "transportCostEur": 75.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1605"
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
  "traceId": "d00ad695e56929f12807f6861d9ac728"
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
  "traceId": "b47eb89195f17a57be4d48bd2da6acdf"
}
```

## `POST /api/v1/inventory/warehouse-routes/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/csv?dryRun=false`

```text
--a0c8c552-78f1-4ea9-b0b9-7bdd8d307994
Content-Disposition: form-data; name=file; filename=routes.csv; filename*=utf-8''routes.csv

from_code,to_code,distance_km,transit_hours,transport_cost_eur
RNVRSSE,ROXMNHF,50,2,30
ROXMNHF,RNVRSSE,50,2.5,30

--a0c8c552-78f1-4ea9-b0b9-7bdd8d307994--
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
--96281a2e-2788-4d6b-bbd9-eba33441219e
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--96281a2e-2788-4d6b-bbd9-eba33441219e--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b3e388d0d14dff36b8b12601c443ea0f",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouse-routes/{from}/{to}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/10/11/archive` with `If-Match: "1630"`

Response: `200`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RWLLXSY",
  "toWarehouseId": 11,
  "toCode": "RCMOSOG",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": true,
  "openTransfers": 0,
  "version": "1632"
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
  "traceId": "91be7924b748e6d79f8278217c7635a6"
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
  "traceId": "53471880cf38bb93f676088918260d16",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouse-routes/{from}/{to}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouse-routes/10/11/restore` with `If-Match: "1632"`

Response: `200`

```json
{
  "fromWarehouseId": 10,
  "fromCode": "RWLLXSY",
  "toWarehouseId": 11,
  "toCode": "RCMOSOG",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1634"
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
  "traceId": "a421856ce1f4325f4e11f03cefcbd6e4",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses`

**Typical: 201**

Request: `POST /api/v1/inventory/warehouses`

```json
{
  "code": "QKZDXPA",
  "name": "Hub QKZDXPA",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9
}
```

Response: `201` with `Location: /api/v1/inventory/warehouses/8`, `ETag: "1458"`

```json
{
  "id": 8,
  "code": "QKZDXPA",
  "name": "Hub QKZDXPA",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1458",
  "isActive": true
}
```

**Error: 403**

Request: `POST /api/v1/inventory/warehouses`

```json
{
  "code": "QMTIUZR",
  "name": "Hub QMTIUZR",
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
  "traceId": "4d161ebce347adb1f6d171d8daf5537f",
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
  "traceId": "100efd0e64ab507f8707b0ab98d0e99c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/csv`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouses/csv?dryRun=true`

```text
--e1be79b7-54c5-4369-a266-590ef776a22e
Content-Disposition: form-data; name=file; filename=export.csv; filename*=utf-8''export.csv

﻿code,name,city,address,is_central_hub,latitude,longitude
KLP,Klaipėda Regional Depot,Klaipėda,,no,55.70329,21.14427
KNS,Kaunas Regional Depot,Kaunas,,no,54.89852,23.90359
MRJ,Marijampolė Regional Depot,Marijampolė,,no,54.55990,23.35410
PNV,Panevėžys Regional Depot,Panevėžys,,no,55.73480,24.35750
…
```

Response: `200`

```json
{
  "dryRun": true,
  "applied": false,
  "rows": 7,
  "created": 0,
  "updated": 0,
  "unchanged": 7,
  "errors": []
}
```

**Error: 401**

Request: `POST /api/v1/inventory/warehouses/csv`

```text
--58344b3e-240c-4607-94ff-1764bc33af25
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--58344b3e-240c-4607-94ff-1764bc33af25--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e74dc08da3023a97a08cceacb1a31854",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouses/8/archive` with `If-Match: "1503"`

Response: `200`

```json
{
  "id": 8,
  "code": "QKZDXPA",
  "name": "Renamed QKZDXPA",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": true,
  "version": "1539",
  "isActive": false
}
```

**Error: 409**

Request: `POST /api/v1/inventory/warehouses/10/archive` with `If-Match: "1602"`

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
  "traceId": "2feffc769350f687d3bc39d53b4e97c9"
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
  "traceId": "a7540079dfe95b5d75aa17143bd6581f",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/inventory/warehouses/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/inventory/warehouses/8/restore` with `If-Match: "1539"`

Response: `200`

```json
{
  "id": 8,
  "code": "QKZDXPA",
  "name": "Renamed QKZDXPA",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1568",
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
  "traceId": "e4e5daa47448d8e7c4d8dd36b4f49726",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/adjustment-reasons/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/adjustment-reasons/11` with `If-Match: "1689"`

```json
{
  "code": "CTE2EEC0_HIST",
  "name": "Broken seal at receipt",
  "direction": "OUT",
  "requiresNote": false
}
```

Response: `200`

```json
{
  "id": 11,
  "code": "CTE2EEC0_HIST",
  "name": "Broken seal at receipt",
  "direction": "OUT",
  "requiresNote": false,
  "isArchived": false,
  "version": "1691"
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/adjustment-reasons/7` with `If-Match: "1658"`

```json
{
  "code": "CT6FC96C_DAMP",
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
  "traceId": "09b09622f364087ec7fbf9db58d57bc9"
}
```

**Error: 409**

Request: `PUT /api/v1/inventory/adjustment-reasons/7` with `If-Match: "1656"`

```json
{
  "code": "CT6FC96C_WET",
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
  "traceId": "a71168328c8fdd41e7c91ef0df70c9ed"
}
```

## `PUT /api/v1/inventory/brands/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/brands/9` with `If-Match: "2070"`

```json
{
  "code": "KB82CA",
  "name": "Renamed brand",
  "countryCode": "DE"
}
```

Response: `200`

```json
{
  "id": 9,
  "code": "KB82CA",
  "name": "Renamed brand",
  "countryCode": "DE",
  "isArchived": false,
  "version": "2089"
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
  "traceId": "9252999d190a81d4286e7d7d7be77c0f",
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
      "employeeId": "1a36a5ee-717d-4789-a56d-77384f3546f0",
      "role": "BRAND_MANAGER"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "1a36a5ee-717d-4789-a56d-77384f3546f0",
    "employeeCode": "E201419",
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
      "employeeId": "2d587948-e44f-426d-a527-6262d1eb4c6d",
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
  "traceId": "3a8719d7ed1fe0b865c8ac15ac3f983d"
}
```

**Error: 403**

Request: `PUT /api/v1/inventory/brands/14/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "1a36a5ee-717d-4789-a56d-77384f3546f0",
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
  "traceId": "0cb318b6fc0d8700b4f3af513bbcabb9",
  "code": "SS-AUTH-004"
}
```

## `PUT /api/v1/inventory/manufacturers/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/manufacturers/4` with `If-Match: "2649"`

```json
{
  "code": "M_JDEUTG",
  "name": "Example maker JDEUTG GmbH",
  "countryCode": "DE",
  "website": null
}
```

Response: `200`

```json
{
  "id": 4,
  "code": "M_JDEUTG",
  "name": "Example maker JDEUTG GmbH",
  "countryCode": "DE",
  "website": null,
  "isArchived": false,
  "version": "2651"
}
```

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
  "traceId": "a455d2560f51ea7db9606dc5c37ca978",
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
      "employeeId": "3de08924-1859-420d-8557-6a312fe14fbb",
      "role": "account_manager"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "3de08924-1859-420d-8557-6a312fe14fbb",
    "employeeCode": "E532947",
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
      "employeeId": "6fdd3734-9b91-4186-b29d-f57de452cfc3",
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
  "traceId": "379a3b78b47b4a9053826ec949b75af3"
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
  "traceId": "238ed06ca4d697a0d0fc1ce2d312647c",
  "code": "SS-AUTH-004"
}
```

## `PUT /api/v1/inventory/part-analogues/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/part-analogues/10` with `If-Match: "2073"`

```json
{
  "linkType": "supersedes",
  "replacingPartId": 25,
  "scalingFactor": 1,
  "validFrom": "2026-12-10",
  "note": null,
  "reason": "A16A5CF catalogue says A replaces B"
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
  "version": "2075"
}
```

**Error: 400**

Request: `PUT /api/v1/inventory/part-analogues/10` with `If-Match: "2073"`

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
  "traceId": "9556f174dd63ae10ca9bd78ad5fc510e"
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
  "traceId": "bdbb28b832f875c7cc8845f4422fa559",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/parts/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/parts/11` with `If-Match: "1724"`

```json
{
  "code": "P95853F-1",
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
  "oemPartNumber": "P95853F-1",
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
  "version": "1739"
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/parts/11` with `If-Match: "1739"`

```json
{
  "code": "P95853F-1",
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
  "traceId": "a0774c69120952e206852819716fb818"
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
  "traceId": "bd89bb24c88327114110cb27bc34c259",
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
      "employeeId": "1cf36352-2384-4a36-9f83-7b3a1a7d6d0e",
      "role": "buyer"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "1cf36352-2384-4a36-9f83-7b3a1a7d6d0e",
    "employeeCode": "E536170",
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
  "traceId": "9c15a25505d1e83b094aaf06d917ba45",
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
  "traceId": "166d1a37001b684792b01ede8b652d1f",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/stock/{warehouseId}/{partId}/levels`

**Typical: 200**

Request: `PUT /api/v1/inventory/stock/3/19/levels` with `If-Match: "2004"`

```json
{
  "safetyStock": 6,
  "maxStock": 30
}
```

Response: `200`

```json
{
  "warehouseId": 3,
  "warehouseCode": "KLP",
  "partId": 19,
  "brandCode": "JD",
  "oemPartNumber": "SQ3EBA74-040",
  "description": "Stock test part",
  "unitOfMeasure": "PCS",
  "onHand": 12.0,
  "reserved": 0.0,
  "available": 12.0,
  "safetyStock": 6.0,
  "maxStock": 30.0,
  "inTransit": 0,
  "status": "ok",
  "lastMovementAt": "2026-12-10T16:57:29.36448+00:00"
}
```

**Error: 409**

Request: `PUT /api/v1/inventory/stock/3/19/levels` with `If-Match: "2004"`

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
  "traceId": "fb6e58d953271f814d2fadaad7c139f5"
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
  "traceId": "ba25d897fa75b91017359e814ae77292"
}
```

## `PUT /api/v1/inventory/warehouse-routes/{from}/{to}`

**Typical: 200**

Request: `PUT /api/v1/inventory/warehouse-routes/10/11` with `If-Match: "1605"`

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
  "fromCode": "RWLLXSY",
  "toWarehouseId": 11,
  "toCode": "RCMOSOG",
  "distanceKm": 121.0,
  "transitHours": 3.0,
  "transportCostEur": 80.0,
  "isArchived": false,
  "openTransfers": 0,
  "version": "1630"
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
  "traceId": "48a0bc600fae6dfa0d7a113954b4f200"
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
  "traceId": "78a8fb19ed77282c5712bc16cf4ad523",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/inventory/warehouses/{id}`

**Typical: 200**

Request: `PUT /api/v1/inventory/warehouses/8` with `If-Match: "1458"`

```json
{
  "code": "QKZDXPA",
  "name": "Renamed QKZDXPA",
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
  "code": "QKZDXPA",
  "name": "Renamed QKZDXPA",
  "city": "Testville",
  "address": null,
  "isCentralHub": false,
  "latitude": 55.1,
  "longitude": 23.9,
  "isArchived": false,
  "version": "1503",
  "isActive": true
}
```

**Error: 422**

Request: `PUT /api/v1/inventory/warehouses/9` with `If-Match: "1596"`

```json
{
  "code": "ZZZZZ",
  "name": "Hub QARKPZE",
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
  "traceId": "989f6dd58d654c4d78f6551498230772"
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
  "traceId": "4c48ece3d3d270bad747ea7f8938961f",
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
      "employeeId": "1722226d-11d1-46be-89d4-80da62e6d9ad",
      "role": "KEEPER"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "1722226d-11d1-46be-89d4-80da62e6d9ad",
    "employeeCode": "E679251",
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
      "employeeId": "0d9e5737-ea9c-4a3b-9423-516ccb4add29",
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
  "traceId": "ce588505cb8df5332575048f18b5e61f"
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
  "traceId": "1fe102cf3b98e8b15badbd974c07bed1"
}
```
