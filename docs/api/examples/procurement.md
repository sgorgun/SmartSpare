# Examples: procurement

Real exchanges of the `procurement` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/procurement.md).

## `DELETE /api/v1/procurement/approval-thresholds/{currency}`

**Typical: 204**

Request: `DELETE /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1777"`

Response: `204`, no body

**Error: 404**

Request: `DELETE /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1777"`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The currency has no approval threshold, so every order in it needs approval.",
  "code": "Procurement.ApprovalThresholdNotFound",
  "traceId": "19dcb55a46391c8638672d82af214e58"
}
```

**Error: 401**

Request: `DELETE /api/v1/procurement/approval-thresholds/EUR`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b9355d750b310cd949561ef829258123",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/approval-thresholds`

**Typical: 200**

Request: `GET /api/v1/procurement/approval-thresholds`

Response: `200`

```json
[
  {
    "currencyCode": "EUR",
    "amount": 5000.0,
    "version": "874"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/approval-thresholds`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "11298f35b92f9afe322024d6c04f157a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/goods-receipts`

**Typical: 200**

Request: `GET /api/v1/procurement/goods-receipts`

Response: `200`

```json
{
  "items": [
    {
      "id": 2,
      "number": "GR-2026-000002",
      "supplierId": 3,
      "supplierCode": "AGCO-PD",
      "warehouseId": 2,
      "warehouseCode": "KNS",
      "deliveryNote": null,
      "receivedAt": "2026-12-10T16:57:19.937425+00:00",
      "lineCount": 2
    },
    {
      "id": 1,
      "number": "GR-2026-000001",
      "supplierId": 2,
      "supplierCode": "JD-PD",
      "warehouseId": 1,
      "warehouseCode": "VLN",
      "deliveryNote": "DN-T001-01",
      "receivedAt": "2026-12-10T16:57:19.937425+00:00",
      "lineCount": 2
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 2
}
```

**Error: 401**

Request: `GET /api/v1/procurement/goods-receipts`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c83016a1ed35d2f0be1ee03ef1ed56e1",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/goods-receipts/receivable-lines`

**Typical: 200**

Request: `GET /api/v1/procurement/goods-receipts/receivable-lines?supplierId=45&warehouseId=3`

Response: `200`

```json
[
  {
    "purchaseOrderLineId": 23,
    "purchaseOrderId": 21,
    "orderNumber": "PO-2026-000020",
    "partId": -1381270,
    "oemPartNumber": "PO3D79A8-OIL",
    "description": "Engine oil",
    "quantity": 40.0,
    "receivedQty": 0.0,
    "openQty": 40.0,
    "expectedArrivalDate": "2026-12-24"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/goods-receipts/receivable-lines?supplierId=1&warehouseId=1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c9a2bc82f91c6f8f3f213ac1de9683f3",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/goods-receipts/{id}`

**Typical: 200**

Request: `GET /api/v1/procurement/goods-receipts/1`

Response: `200`

```json
{
  "receipt": {
    "id": 1,
    "number": "GR-2026-000001",
    "supplierId": 2,
    "supplierCode": "JD-PD",
    "warehouseId": 1,
    "warehouseCode": "VLN",
    "deliveryNote": "DN-T001-01",
    "receivedAt": "2026-12-10T16:57:19.937425+00:00",
    "lineCount": 2
  },
  "lines": [
    {
      "id": 1,
      "purchaseOrderLineId": 1,
      "orderNumber": "PO-2026-000001",
      "partId": 208,
      "oemPartNumber": "RE900001",
      "quantity": 30.0,
      "unitCost": 39.9
    },
    {
      "id": 2,
      "purchaseOrderLineId": 2,
      "orderNumber": "PO-2026-000001",
      "partId": 209,
      "oemPartNumber": "RE900002",
      "quantity": 30.0,
      "unitCost": 44.2
    }
  ]
}
```

**Error: 401**

Request: `GET /api/v1/procurement/goods-receipts/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "84141e16f50897a38f05369c10c4afe0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/lead-time-policy`

**Typical: 200**

Request: `GET /api/v1/procurement/lead-time-policy`

Response: `200`

```json
{
  "defaultLeadTimeDays": 30,
  "version": "870"
}
```

**Error: 401**

Request: `GET /api/v1/procurement/lead-time-policy`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "89f4b227716e447010a9a282af121d33",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/parts/{partId}/suppliers`

**Typical: 200**

Request: `GET /api/v1/procurement/parts/914194434/suppliers`

Response: `200`

```json
[
  {
    "id": 6,
    "supplierId": 10,
    "supplierCode": "B-AUYTCY",
    "supplierName": "Second AUYTCY",
    "partId": 914194434,
    "brandCode": "TST",
    "oemPartNumber": "P-AUYTCY",
    "partDescription": "Test part",
    "supplierPartNumber": null,
    "moq": 4.0,
    "packSize": 2.0,
    "leadTimeDays": 14,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": null,
    "priceCurrency": null,
    "version": "2384"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/parts/1/suppliers`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b1cfdf296b91893c99c90990a0a95f9c",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/purchase-orders`

**Typical: 200**

Request: `GET /api/v1/procurement/purchase-orders?supplierId=31&status=draft`

Response: `200`

```json
{
  "items": [
    {
      "id": 14,
      "number": "PO-2026-000014",
      "supplierId": 31,
      "supplierCode": "E-PO70DE27",
      "supplierName": "Euro PO70DE27",
      "warehouseId": 3,
      "warehouseCode": "",
      "status": "draft",
      "isUrgent": false,
      "currencyCode": "EUR",
      "totalAmount": 920.0,
      "expectedArrivalDate": null,
      "createdAt": "2026-12-10T16:57:49.196565+00:00",
      "submittedAt": null,
      "approvalRequired": null,
      "releaseKind": null,
      "releasedAt": null,
      "releaseNote": null,
      "version": "1910"
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/procurement/purchase-orders`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "70cfc91c710d1a37a80c741d583065ed",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/purchase-orders/{id}`

**Typical: 200**

Request: `GET /api/v1/procurement/purchase-orders/6`

Response: `200`

```json
{
  "order": {
    "id": 6,
    "number": "PO-2026-000006",
    "supplierId": 17,
    "supplierCode": "E-POA3D10A",
    "supplierName": "Euro POA3D10A",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "pendingApproval",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 9200.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:57:36.234094+00:00",
    "submittedAt": "2026-12-10T16:57:36.258061+00:00",
    "approvalRequired": true,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1693"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 7,
      "partId": -1318937,
      "brandCode": "JD",
      "oemPartNumber": "POA3D10A-OIL",
      "description": "Engine oil",
      "quantity": 200.0,
      "unitPrice": 46.0,
      "lineAmount": 9200.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "approve",
    "returnToDraft",
    "cancel"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 401**

Request: `GET /api/v1/procurement/purchase-orders/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "71a98f4a6aca28055168a12fc8db9035",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/purchase-orders/{id}/export.csv`

**Typical: 200**

Request: `GET /api/v1/procurement/purchase-orders/20/export.csv`

Response: `200`

```csv
﻿order_number,supplier_code,supplier_part_number,oem_part_number,description,quantity,unit_price,currency,line_amount,expected_date
PO-2026-000019,E-PO403D90,SUP-PO403D90,PO403D90-OIL,Engine oil,20,46.00,EUR,920.00,2026-12-24
```

**Error: 409**

Request: `GET /api/v1/procurement/purchase-orders/20/export.csv`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A purchase order that is approved has no supplier file; export it first.",
  "code": "Procurement.NotExported",
  "traceId": "80dffa487ffa7e2110bfbe49c0ea4e42"
}
```

**Error: 401**

Request: `GET /api/v1/procurement/purchase-orders/1/export.csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "27b22ce64f478296695d833c7ad4c7fd",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/purchase-orders/{id}/history`

**Typical: 200**

Request: `GET /api/v1/procurement/purchase-orders/2/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:30.284896+00:00",
      "action": "changed",
      "actor": null,
      "changes": [
        {
          "field": "Cancel reason",
          "from": null,
          "to": "Supplier cannot deliver"
        },
        {
          "field": "Status",
          "from": "approved",
          "to": "cancelled"
        }
      ],
      "reason": "Supplier cannot deliver"
    },
    {
      "at": "2026-12-10T16:57:30.203057+00:00",
      "action": "changed",
      "actor": null,
      "changes": [
        {
          "field": "Expected arrival",
          "from": null,
          "to": "2026-12-24"
        },
        {
          "field": "Release",
          "from": null,
          "to": "AUTO_BELOW_THRESHOLD"
        },
        {
          "field": "Released",
          "from": null,
          "to": "2026-12-10T16:57:30.168825+00:00"
        }
      ],
      "reason": null
    },
    {
      "at": "2026-12-10T16:57:30.201208+00:00",
      "action": "changed",
      "actor": null,
      "changes": [
        {
          "field": "Approval required",
          "from": null,
          "to": "false"
        },
        {
          "field": "Status",
          "from": "draft",
          "to": "pending_approval"
        },
        {
          "field": "Submitted",
          "from": null,
          "to": "2026-12-10T16:57:30.168825+00:00"
        }
      ],
      "reason": null
    }
  ],
  "page": 1,
  "pageSize": 20,
  "totalCount": 6
}
```

**Error: 404**

Request: `GET /api/v1/procurement/purchase-orders/999999999/history`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The purchase order does not exist.",
  "code": "Procurement.PurchaseOrderNotFound",
  "traceId": "58acf5a1d1b0d75a9beae901d03bc22c"
}
```

**Error: 401**

Request: `GET /api/v1/procurement/purchase-orders/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3f5e3b49e12b85d94c3787c2630c5218",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-parts/csv`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-parts/csv`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary,supplier_part_number
A-HWFFBC,TST,P-HWFFBC,10,5,28,true,SP-1
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-parts/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7bea9864facd7f8078b9037b60108f8b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-parts/csv/template`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-parts/csv/template`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary,supplier_part_number
CLAAS-PL,CLAAS,0011-2233,10,5,28,true,CPL-0011-2233
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-parts/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "8c877f898a56e19c09c6fd5ffa436801",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-parts/{id}/prices`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-parts/1/prices`

Response: `200`

```json
[
  {
    "id": 1,
    "validFrom": "2026-12-10",
    "unitPrice": 18.4,
    "currencyCode": "PLN",
    "state": "current"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-parts/1/prices`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "37eb777ec00b5a8dd8dc9cc4aa32978e",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-prices/csv`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-prices/csv`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,valid_from,unit_price,currency_code
A-HWFFBC,TST,P-HWFFBC,2026-12-10,7.50,EUR
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-prices/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a285ff73c88ba597dc58fbfe83a1c5ae",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-prices/csv/template`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-prices/csv/template`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,valid_from,unit_price,currency_code
CLAAS-PL,CLAAS,0011-2233,2027-01-01,19.10,EUR
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-prices/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "536f00d94ccfde97d514c460128d8904",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers?search=A-CAZMMW`

Response: `200`

```json
{
  "items": [
    {
      "id": 7,
      "code": "A-CAZMMW",
      "name": "First CAZMMW",
      "countryCode": "DE",
      "orderEmail": null,
      "defaultLeadTimeDays": 20,
      "currencyCode": "EUR",
      "isArchived": false,
      "version": "1790"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e6f70344409e1985dc688ca0682dfb8d",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/csv`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/csv`

Response: `200`

```csv
﻿code,name,country_code,order_email,default_lead_time_days,currency_code
AGCO-PD,AGCO Parts Division (demo),DE,orders@agco-parts.example,30,EUR
BALTIC-AP,Baltic Agro Parts UAB (demo),LT,orders@baltic-agro.example,7,EUR
CLAAS-PL,CLAAS Parts Logistics (demo),DE,orders@claas-parts.example,28,EUR
CNH-PD,CNH Industrial Parts (demo),IT,orders@cnh-parts.example,42,EUR
JD-PD,John Deere Parts Distribution (demo),DE,orders@jd-parts.example,35,EUR
LEMKEN-SP,Lemken Service Parts (demo),DE,orders@lemken-parts.example,21,EUR
VAD-SP,Väderstad Spare Parts (demo),SE,orders@vaderstad-parts.example,21,EUR
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "42d89ce05547e1461cca469e1c36e917",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/csv/template`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/csv/template`

Response: `200`

```csv
﻿code,name,country_code,order_email,default_lead_time_days,currency_code
CLAAS-PL,CLAAS Parts Logistics,DE,orders@claas-parts.example,28,EUR
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/csv/template`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "de75abd8752e538aa3d2072d432d9798",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/lookup`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/lookup`

Response: `200`

```json
[
  {
    "id": 3,
    "code": "AGCO-PD",
    "name": "AGCO Parts Division (demo)",
    "detail": "EUR"
  },
  {
    "id": 7,
    "code": "BALTIC-AP",
    "name": "Baltic Agro Parts UAB (demo)",
    "detail": "EUR"
  },
  {
    "id": 1,
    "code": "CLAAS-PL",
    "name": "CLAAS Parts Logistics (demo)",
    "detail": "EUR"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/lookup`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "bb550eb7bab68b3d14b2c894e0021e0a",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/5`

Response: `200` with `ETag: "1531"`

```json
{
  "id": 5,
  "code": "T-TBMMBD",
  "name": "Supplier T-TBMMBD",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1531"
}
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3999a43e5b107cc1804b34ddccbfc5e5",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}/contacts`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/4/contacts`

Response: `200`

```json
[
  {
    "id": 2,
    "supplierId": 4,
    "fullName": "J. T.",
    "jobTitle": null,
    "email": null,
    "phone": null,
    "note": null,
    "anonymisedAt": null,
    "version": "1508",
    "masked": true
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/1/contacts`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e001335b4c4431872702fca7c6b75058",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}/history`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/1/history`

Response: `200`

```json
{
  "items": [
    {
      "at": "2026-12-10T16:57:20.01129+00:00",
      "action": "created",
      "actor": null,
      "changes": [
        {
          "field": "Code",
          "from": null,
          "to": "CLAAS-PL"
        },
        {
          "field": "Country",
          "from": null,
          "to": "DE"
        },
        {
          "field": "Currency",
          "from": null,
          "to": "EUR"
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

Request: `GET /api/v1/procurement/suppliers/1/history`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "ee6f8efeedcd0abec8284125317dabdd",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}/orderable-parts`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/53/orderable-parts`

Response: `200`

```json
[
  {
    "partId": -1277390,
    "brandCode": "JD",
    "oemPartNumber": "PO9CF2AB-OIL",
    "description": "Engine oil",
    "supplierPartNumber": null,
    "moq": 20.0,
    "packSize": 20.0,
    "unitPrice": 46.0,
    "currencyCode": "EUR",
    "leadTimeDays": 14,
    "isPrimary": false
  }
]
```

**Error: 404**

Request: `GET /api/v1/procurement/suppliers/999999/orderable-parts`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The supplier does not exist.",
  "code": "Procurement.SupplierNotFound",
  "traceId": "91a86575fc5ceb628a44661bd59aa8db"
}
```

**Error: 403**

Request: `GET /api/v1/procurement/suppliers/53/orderable-parts`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "dd098b50c7acc4d99f1bb3c98f3fecc4",
  "code": "SS-AUTH-004"
}
```

## `GET /api/v1/procurement/suppliers/{id}/parts`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/1/parts`

Response: `200`

```json
[
  {
    "id": 39,
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "partId": 206,
    "brandCode": "CLAAS",
    "oemPartNumber": "0001970050",
    "partDescription": "Engine oil 15W-40 CLAAS AGRIMOT",
    "supplierPartNumber": "0001970050",
    "moq": 20.0,
    "packSize": 20.0,
    "leadTimeDays": 39,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": 6.2,
    "priceCurrency": "EUR",
    "version": "988"
  },
  {
    "id": 40,
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "partId": 207,
    "brandCode": "CLAAS",
    "oemPartNumber": "0001970120",
    "partDescription": "Transmission oil CLAAS AGRIGEAR",
    "supplierPartNumber": "0001970120",
    "moq": 20.0,
    "packSize": 20.0,
    "leadTimeDays": 40,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": 7.4,
    "priceCurrency": "EUR",
    "version": "988"
  },
  {
    "id": 38,
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "partId": 205,
    "brandCode": "CLAAS",
    "oemPartNumber": "0006673220",
    "partDescription": "Drive belt threshing drum LEXION",
    "supplierPartNumber": "0006673220",
    "moq": 1.0,
    "packSize": 1.0,
    "leadTimeDays": 38,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": 186.0,
    "priceCurrency": "EUR",
    "version": "988"
  }
]
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/1/parts`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "f2e43ad17c2aca6391e1ae9cdda0f089",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}/responsibles`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/1/responsibles`

Response: `200`

```json
[]
```

**Error: 401**

Request: `GET /api/v1/procurement/suppliers/1/responsibles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7af878cc3b3b352e6de4e60fe803fa44",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/goods-receipts`

**Typical: 201**

Request: `POST /api/v1/procurement/goods-receipts`

```json
{
  "supplierId": 21,
  "warehouseId": 3,
  "deliveryNote": null,
  "lines": [
    {
      "purchaseOrderLineId": 9,
      "quantity": 25
    }
  ]
}
```

Response: `201` with `Location: /api/v1/procurement/goods-receipts/2`

```json
{
  "receipt": {
    "id": 2,
    "number": "GR-2026-000002",
    "supplierId": 21,
    "supplierCode": "E-PO9959D2",
    "warehouseId": 3,
    "warehouseCode": "",
    "deliveryNote": null,
    "receivedAt": "2026-12-10T16:57:39.953726+00:00",
    "lineCount": 1
  },
  "lines": [
    {
      "id": 2,
      "purchaseOrderLineId": 9,
      "orderNumber": "PO-2026-000008",
      "partId": -1007369,
      "oemPartNumber": "PO9959D2-OIL",
      "quantity": 25.0,
      "unitCost": 46.0
    }
  ]
}
```

**Error: 422**

Request: `POST /api/v1/procurement/goods-receipts`

```json
{
  "supplierId": 51,
  "warehouseId": 3,
  "deliveryNote": null,
  "lines": [
    {
      "purchaseOrderLineId": 27,
      "quantity": 21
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
  "detail": "Part POF91E43-OIL: 21 exceeds the open quantity 20 of purchase order PO-2026-000023; an over-receipt is refused.",
  "code": "SS403",
  "traceId": "6da87cf2eb61b04e75d5b6331ccf96b4"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/goods-receipts`

```json
{
  "supplierId": 29,
  "warehouseId": 3,
  "deliveryNote": null,
  "lines": [
    {
      "purchaseOrderLineId": 14,
      "quantity": 1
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
  "detail": "Purchase order PO-2026-000013 is draft and cannot be received.",
  "code": "SS300",
  "traceId": "96c487dd237211ce3f9f7f7ce8877703"
}
```

## `POST /api/v1/procurement/purchase-orders`

**Typical: 201**

Request: `POST /api/v1/procurement/purchase-orders`

```json
{
  "supplierId": 58,
  "warehouseId": 3,
  "isUrgent": false,
  "urgentReason": null,
  "lines": [
    {
      "partId": -2962118,
      "quantity": 1
    }
  ]
}
```

Response: `201` with `Location: /api/v1/procurement/purchase-orders/26`

```json
{
  "order": {
    "id": 26,
    "number": "PO-2026-000025",
    "supplierId": 58,
    "supplierCode": "Z-POB67054",
    "supplierName": "Zloty POB67054",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "PLN",
    "totalAmount": 3.1,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:58:09.437677+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "2254"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 29,
      "partId": -2962118,
      "brandCode": "JD",
      "oemPartNumber": "POB67054-FLT",
      "description": "Oil filter",
      "quantity": 1.0,
      "unitPrice": 3.1,
      "lineAmount": 3.1,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "editLines",
    "refreshPrices",
    "submit"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 422**

Request: `POST /api/v1/procurement/purchase-orders`

```json
{
  "supplierId": 8,
  "warehouseId": 3,
  "isUrgent": false,
  "urgentReason": null,
  "lines": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The supplier Z-PO68FE49 is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "a557a72082ae3eddca972a4143ea9850"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/purchase-orders`

```json
{
  "supplierId": 31,
  "warehouseId": 3,
  "isUrgent": false,
  "urgentReason": null,
  "lines": null
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "398d2fe9e789462acba2668161424203",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/approve`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/6/approve` with `If-Match: "1693"`

Response: `200`

```json
{
  "order": {
    "id": 6,
    "number": "PO-2026-000006",
    "supplierId": 17,
    "supplierCode": "E-POA3D10A",
    "supplierName": "Euro POA3D10A",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "approved",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 9200.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:57:36.234094+00:00",
    "submittedAt": "2026-12-10T16:57:36.258061+00:00",
    "approvalRequired": true,
    "releaseKind": "APPROVED",
    "releasedAt": "2026-12-10T16:57:36.293477+00:00",
    "releaseNote": "Released by approval",
    "version": "1694"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 7,
      "partId": -1318937,
      "brandCode": "JD",
      "oemPartNumber": "POA3D10A-OIL",
      "description": "Engine oil",
      "quantity": 200.0,
      "unitPrice": 46.0,
      "lineAmount": 9200.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "returnToDraft",
    "cancel"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 409**

Request: `POST /api/v1/procurement/purchase-orders/6/approve` with `If-Match: "1693"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "d6074888e3b4215a3ee3f02936bfe3b9"
}
```

**Error: 400**

Request: `POST /api/v1/procurement/purchase-orders/6/approve`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "Send the version of the purchase order you read as If-Match, so a concurrent change is not overwritten.",
  "code": "Procurement.VersionRequired",
  "traceId": "ed96227954dc0b1a32c279c7a2463465"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/cancel`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/12/cancel` with `If-Match: "1882"`

```json
{
  "reason": "Not needed"
}
```

Response: `200`

```json
{
  "order": {
    "id": 12,
    "number": "PO-2026-000012",
    "supplierId": 29,
    "supplierCode": "E-POA91DCD",
    "supplierName": "Euro POA91DCD",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "cancelled",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:57:48.111987+00:00",
    "submittedAt": "2026-12-10T16:57:48.147675+00:00",
    "approvalRequired": false,
    "releaseKind": "AUTO_BELOW_THRESHOLD",
    "releasedAt": "2026-12-10T16:57:48.147675+00:00",
    "releaseNote": "Released automatically: below the EUR threshold",
    "version": "1884"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 13,
      "partId": -1602034,
      "brandCode": "JD",
      "oemPartNumber": "POA91DCD-OIL",
      "description": "Engine oil",
      "quantity": 20.0,
      "unitPrice": 46.0,
      "lineAmount": 920.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 400**

Request: `POST /api/v1/procurement/purchase-orders/10/cancel` with `If-Match: "1822"`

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
  "detail": "Give a reason of at most 300 characters.",
  "code": "Procurement.ReasonRequired",
  "traceId": "7b190072aade5017e8272b0d34ca2ab0"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/purchase-orders/16/cancel` with `If-Match: "1968"`

```json
{
  "reason": "Not mine"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "Every part of the purchase order must belong to one of your brands.",
  "code": "Procurement.OutOfBrandScope",
  "traceId": "931489916a3a7a74468cf2a6bea3a740"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/export`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/10/export` with `If-Match: "1819"`

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "PO-2026-000010",
    "supplierId": 25,
    "supplierCode": "E-PO7B8B29",
    "supplierName": "Euro PO7B8B29",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "exported",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:57:44.718663+00:00",
    "submittedAt": "2026-12-10T16:57:44.752588+00:00",
    "approvalRequired": false,
    "releaseKind": "AUTO_BELOW_THRESHOLD",
    "releasedAt": "2026-12-10T16:57:44.752588+00:00",
    "releaseNote": "Released automatically: below the EUR threshold",
    "version": "1822"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 11,
      "partId": -1460605,
      "brandCode": "JD",
      "oemPartNumber": "PO7B8B29-OIL",
      "description": "Engine oil",
      "quantity": 20.0,
      "unitPrice": 46.0,
      "lineAmount": 920.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 401**

Request: `POST /api/v1/procurement/purchase-orders/1/export`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "388b467b89add8a9e53519e6fb6a9df1",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/refresh-prices`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/2/refresh-prices` with `If-Match: "1605"`

Response: `200`

```json
{
  "order": {
    "id": 2,
    "number": "PO-2026-000002",
    "supplierId": 9,
    "supplierCode": "E-POC5CA9E",
    "supplierName": "Euro POC5CA9E",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 1000.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:57:29.779986+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1612"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 1,
      "partId": -1471975,
      "brandCode": "JD",
      "oemPartNumber": "POC5CA9E-OIL",
      "description": "Engine oil",
      "quantity": 20.0,
      "unitPrice": 50.0,
      "lineAmount": 1000.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "editLines",
    "refreshPrices",
    "submit"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 401**

Request: `POST /api/v1/procurement/purchase-orders/1/refresh-prices`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b5b6ae2ea15df71b458ce2d7b03179bb",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/return-to-draft`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/13/return-to-draft` with `If-Match: "1888"`

```json
{
  "reason": "Change"
}
```

Response: `200`

```json
{
  "order": {
    "id": 13,
    "number": "PO-2026-000013",
    "supplierId": 29,
    "supplierCode": "E-POA91DCD",
    "supplierName": "Euro POA91DCD",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:57:48.178024+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1890"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 14,
      "partId": -1602034,
      "brandCode": "JD",
      "oemPartNumber": "POA91DCD-OIL",
      "description": "Engine oil",
      "quantity": 20.0,
      "unitPrice": 46.0,
      "lineAmount": 920.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "cancel"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 409**

Request: `POST /api/v1/procurement/purchase-orders/18/return-to-draft` with `If-Match: "2053"`

```json
{
  "reason": "Undo"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A purchase order with received goods cannot be returned to draft.",
  "code": "SS300",
  "traceId": "2db6abd4cf968cbdc92908cdad15de2c"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/purchase-orders/1/return-to-draft`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "5ff2329840a974b4511c19e87014b3cf",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/submit`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/26/submit`

Response: `200`

```json
{
  "order": {
    "id": 26,
    "number": "PO-2026-000025",
    "supplierId": 58,
    "supplierCode": "Z-POB67054",
    "supplierName": "Zloty POB67054",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "pendingApproval",
    "isUrgent": false,
    "currencyCode": "PLN",
    "totalAmount": 3.1,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:58:09.437677+00:00",
    "submittedAt": "2026-12-10T16:58:09.463431+00:00",
    "approvalRequired": true,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "2255"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 29,
      "partId": -2962118,
      "brandCode": "JD",
      "oemPartNumber": "POB67054-FLT",
      "description": "Oil filter",
      "quantity": 1.0,
      "unitPrice": 3.1,
      "lineAmount": 3.1,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [],
  "priceChanges": [],
  "approveBlockedBy": "Four-eyes rule: purchase order PO-2026-000025 must be approved by someone other than its author."
}
```

**Error: 409**

Request: `POST /api/v1/procurement/purchase-orders/46/submit`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A purchase order that is approved cannot be changed; only a draft can.",
  "code": "SS300",
  "traceId": "a7cdd6897636153fef40e29fd2f5220a"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/purchase-orders/1/submit`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "e0e9bd1ca6b113f5d9c501731be7f433",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/csv`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/csv?dryRun=false`

```text
--b23789a0-b0c3-4393-a0d4-833bc078764e
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=import.csv; filename*=utf-8''import.csv

supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary
B-AUYTCY,TST,P-AUYTCY,4,2,14,true

--b23789a0-b0c3-4393-a0d4-833bc078764e--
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

**Error: 401**

Request: `POST /api/v1/procurement/supplier-parts/csv`

```text
--6da944d8-d849-442e-a401-85ef327c253f
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--6da944d8-d849-442e-a401-85ef327c253f--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "33b64b3bf8c2810a64e7eb08ec9fa8d5",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/1/archive` with `If-Match: "2631"`

Response: `200`

```json
{
  "id": 1,
  "supplierId": 3,
  "supplierCode": "L-JKLANH",
  "supplierName": "Lead JKLANH",
  "partId": 922883473,
  "brandCode": "TST",
  "oemPartNumber": "L-JKLANH",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 35,
  "isPrimary": false,
  "isArchived": true,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2635"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/supplier-parts/4/archive` with `If-Match: "1783"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "ordered on 1 open purchase order(s)"
  ],
  "traceId": "cdf87b6190f9c9982d659adb7f69dda5"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/supplier-parts/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b88e36e571f1097f7bca1205909fa390",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/prices`

**Typical: 201**

Request: `POST /api/v1/procurement/supplier-parts/1/prices`

```json
{
  "validFrom": "2026-12-10",
  "unitPrice": 18.4,
  "currencyCode": null
}
```

Response: `201` with `Location: /api/v1/procurement/supplier-parts/1/prices`

```json
{
  "id": 1,
  "validFrom": "2026-12-10",
  "unitPrice": 18.4,
  "currencyCode": "PLN",
  "state": "current"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/supplier-parts/1/prices`

```json
{
  "validFrom": "2026-12-09",
  "unitPrice": 17,
  "currencyCode": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "A price starts today or later; the price of a past day never changes.",
  "code": "SS503",
  "traceId": "892892f94696fc45e650559f2c15e801"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/supplier-parts/1/prices`

```json
{
  "validFrom": "2026-12-10",
  "unitPrice": 19,
  "currencyCode": null
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A price already starts on this day; withdraw it (if it has not started) or choose another day.",
  "code": "Procurement.PriceExists",
  "traceId": "2913244181024669db452fb377608562"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/prices/{priceId}/withdraw`

**Typical: 204**

Request: `POST /api/v1/procurement/supplier-parts/1/prices/2/withdraw`

Response: `204`, no body

**Error: 422**

Request: `POST /api/v1/procurement/supplier-parts/1/prices/1/withdraw`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Only a price that has not started yet can be withdrawn; enter a new price instead.",
  "code": "SS503",
  "traceId": "401bed5d98081e8b7b7a180d58efbdc1"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/supplier-parts/1/prices/1/withdraw`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "7653ef4e65652b507bd72605d8e50930",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/primary`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/3/primary` with `If-Match: "1768"`

Response: `200`

```json
{
  "id": 3,
  "supplierId": 4,
  "supplierCode": "B-QWDFGL",
  "supplierName": "Second QWDFGL",
  "partId": 904768550,
  "brandCode": "TST",
  "oemPartNumber": "P-QWDFGL",
  "partDescription": "Test part",
  "supplierPartNumber": "SP-B",
  "moq": 10.0,
  "packSize": 5.0,
  "leadTimeDays": 28,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "1770"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/supplier-parts/4/primary` with `If-Match: "1787"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "An archived part supplier cannot be the primary supplier; restore it first.",
  "code": "SS500",
  "traceId": "362f5c1c5abfc096bf159a6e090847f3"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/supplier-parts/5/primary` with `If-Match: "1803"`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "46149c15ce2204fb59f6562c7d2c6914",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/304/restore` with `If-Match: "2687"`

Response: `200`

```json
{
  "id": 304,
  "supplierId": 3,
  "supplierCode": "AGCO-PD",
  "supplierName": "AGCO Parts Division (demo)",
  "partId": 30,
  "brandCode": "CASE",
  "oemPartNumber": "84000030",
  "partDescription": "Fuel filters - premium",
  "supplierPartNumber": "EX-ZZTASH",
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 14,
  "isPrimary": false,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2689"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/supplier-parts/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c122dd4e6c01e503b6eea699a3fcb986",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-prices/csv`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-prices/csv?dryRun=false`

```text
--5fc48d42-cf4a-47c1-8356-1e3194fd9489
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=import.csv; filename*=utf-8''import.csv

supplier_code,brand_code,oem_part_number,valid_from,unit_price
B-AUYTCY,TST,P-AUYTCY,2026-12-10,18.40

--5fc48d42-cf4a-47c1-8356-1e3194fd9489--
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

**Error: 401**

Request: `POST /api/v1/procurement/supplier-prices/csv`

```text
--a91f7707-4ef3-49d2-aa2f-40412d185d84
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--a91f7707-4ef3-49d2-aa2f-40412d185d84--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "a1496c67dcb709e62f3f55fe9ae8fcfc",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-NTGFCV",
  "name": "Supplier T-NTGFCV",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN"
}
```

Response: `201` with `Location: /api/v1/procurement/suppliers/1`, `ETag: "1448"`

```json
{
  "id": 1,
  "code": "T-NTGFCV",
  "name": "Supplier T-NTGFCV",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1448"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-FVIPXI",
  "name": "Supplier T-FVIPXI",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "XQZ"
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "A referenced record does not exist or is still in use (fk_supplier_currency).",
  "code": "Database.ForeignKeyViolation",
  "traceId": "779db13cd2f74671c752554e44195d22"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-TBMMBDX",
  "name": "Supplier T-TBMMBD",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN"
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "d8a8592053e66a5858e282420d2d38f6",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/suppliers/csv`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/csv?dryRun=true`

```text
--4850ba9f-103c-489d-a7e9-ac0049b3de4b
Content-Disposition: form-data; name=file; filename=export.csv; filename*=utf-8''export.csv

﻿code,name,country_code,order_email,default_lead_time_days,currency_code
AGCO-PD,AGCO Parts Division (demo),DE,orders@agco-parts.example,30,EUR
BALTIC-AP,Baltic Agro Parts UAB (demo),LT,orders@baltic-agro.example,7,EUR
CLAAS-PL,CLAAS Parts Logistics (demo),DE,orders@claas-parts.example,28,EUR
CNH-PD,CNH Industrial Parts (demo),IT,orders@cnh-parts.example,42,EUR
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

Request: `POST /api/v1/procurement/suppliers/csv`

```text
--0374bbb3-5318-4944-b0cc-363581275f77
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--0374bbb3-5318-4944-b0cc-363581275f77--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "73eb059fb09437bc445cfd83c4eba926",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/6/archive` with `If-Match: "1546"`

Response: `200`

```json
{
  "id": 6,
  "code": "T-LZOJNO",
  "name": "Renamed T-LZOJNO",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": true,
  "version": "1549"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/suppliers/3/archive` with `If-Match: "1465"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record cannot be archived while it is in use.",
  "code": "SS501",
  "reasons": [
    "1 open purchase order(s)",
    "the primary supplier of 1 active part(s); choose another primary supplier first"
  ],
  "traceId": "6ab6636be69be3091edb0b4bc215f827"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/suppliers/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b2afe8c2c78058e3b93dc0bf1b53c90f",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/contacts`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers/3/contacts`

```json
{
  "fullName": "Example Contact ZZTASH",
  "jobTitle": "Sales",
  "email": null,
  "phone": null,
  "note": null
}
```

Response: `201` with `Location: /api/v1/procurement/suppliers/3/contacts/4`

```json
{
  "id": 4,
  "supplierId": 3,
  "fullName": "Example Contact ZZTASH",
  "jobTitle": "Sales",
  "email": null,
  "phone": null,
  "note": null,
  "anonymisedAt": null,
  "version": "2691",
  "masked": false
}
```

**Error: 401**

Request: `POST /api/v1/procurement/suppliers/1/contacts`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "13ade583898b874c3b883b94866f6351",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/contacts/{contactId}/anonymise`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/1/contacts/1/anonymise`

Response: `200`

```json
{
  "id": 1,
  "supplierId": 1,
  "fullName": "Anonymised Contact",
  "jobTitle": null,
  "email": null,
  "phone": null,
  "note": null,
  "anonymisedAt": "2026-12-10T16:57:17.171093+00:00",
  "version": "1452",
  "masked": false
}
```

**Error: 401**

Request: `POST /api/v1/procurement/suppliers/1/contacts/1/anonymise`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "782c6771767fd7c720fee30b92fc89af",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/parts`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers/3/parts`

```json
{
  "partId": 922883473,
  "supplierPartNumber": null,
  "moq": 1,
  "packSize": 1,
  "leadTimeDays": 21,
  "isPrimary": true
}
```

Response: `201` with `Location: /api/v1/procurement/supplier-parts/1`

```json
{
  "id": 1,
  "supplierId": 3,
  "supplierCode": "L-JKLANH",
  "supplierName": "Lead JKLANH",
  "partId": 922883473,
  "brandCode": "TST",
  "oemPartNumber": "L-JKLANH",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 21,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2627"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/suppliers/7/parts`

```json
{
  "partId": 901661975,
  "supplierPartNumber": null,
  "moq": 1,
  "packSize": 1,
  "leadTimeDays": 10,
  "isPrimary": false
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The part is not in the catalogue (or has not reached Procurement yet).",
  "code": "Procurement.UnknownPart",
  "traceId": "76f5bef03398aa657df224f09fdcbb07"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/suppliers/7/parts`

```json
{
  "partId": 901661976,
  "supplierPartNumber": null,
  "moq": 1,
  "packSize": 1,
  "leadTimeDays": 10,
  "isPrimary": false
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The supplier already offers this part; restore or change it instead.",
  "code": "Procurement.PartSupplierExists",
  "traceId": "194fc2aefdfbdfa46f4aedbf5cc135f6"
}
```

## `POST /api/v1/procurement/suppliers/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/6/restore` with `If-Match: "1549"`

Response: `200`

```json
{
  "id": 6,
  "code": "T-LZOJNO",
  "name": "Renamed T-LZOJNO",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1551"
}
```

**Error: 401**

Request: `POST /api/v1/procurement/suppliers/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "0a7fbe0cba688e945877d736ad7b0ac1",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/approval-thresholds/{currency}`

**Typical: 200**

Request: `PUT /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1775"`

```json
{
  "amount": 4500
}
```

Response: `200`

```json
{
  "currencyCode": "CHF",
  "amount": 4500.0,
  "version": "1777"
}
```

**Error: 422**

Request: `PUT /api/v1/procurement/approval-thresholds/XYZ`

```json
{
  "amount": 100
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The currency is not an ISO 4217 code of the reference data.",
  "code": "Procurement.UnknownCurrency",
  "traceId": "2840713117ed55bdd976510b5ca4a8f8"
}
```

**Error: 409**

Request: `PUT /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1775"`

```json
{
  "amount": 9000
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
  "traceId": "0dd889eef9475fe7b142230e6eadd0ec"
}
```

## `PUT /api/v1/procurement/lead-time-policy`

**Typical: 200**

Request: `PUT /api/v1/procurement/lead-time-policy` with `If-Match: "2638"`

```json
{
  "defaultLeadTimeDays": 45
}
```

Response: `200`

```json
{
  "defaultLeadTimeDays": 45,
  "version": "2641"
}
```

**Error: 400**

Request: `PUT /api/v1/procurement/lead-time-policy` with `If-Match: "2638"`

```json
{
  "defaultLeadTimeDays": 400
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
    "Request.DefaultLeadTimeDays": [
      "The default lead time is 1 to 365 days."
    ]
  },
  "code": "Validation",
  "traceId": "d91ea1660a6cce5ce65423f13e07a255"
}
```

**Error: 401**

Request: `PUT /api/v1/procurement/lead-time-policy`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1ef48818e60a8ab91a668943eb2e2887",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/purchase-orders/{id}/lines`

**Typical: 200**

Request: `PUT /api/v1/procurement/purchase-orders/4/lines`

```json
{
  "lines": [
    {
      "partId": -1277683,
      "quantity": 40
    }
  ]
}
```

Response: `200`

```json
{
  "order": {
    "id": 4,
    "number": "PO-2026-000004",
    "supplierId": 13,
    "supplierCode": "E-POCC143D",
    "supplierName": "Euro POCC143D",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 1840.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:57:33.224336+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1650"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 4,
      "partId": -1277683,
      "brandCode": "JD",
      "oemPartNumber": "POCC143D-OIL",
      "description": "Engine oil",
      "quantity": 40.0,
      "unitPrice": 46.0,
      "lineAmount": 1840.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "editLines",
    "refreshPrices",
    "submit"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

**Error: 409**

Request: `PUT /api/v1/procurement/purchase-orders/3/lines`

```json
{
  "lines": [
    {
      "partId": -1168872,
      "quantity": 60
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
  "detail": "A purchase order that is approved cannot be changed; only a draft can.",
  "code": "SS300",
  "traceId": "68279375dc01fd916c6888f229d3cb3b"
}
```

**Error: 401**

Request: `PUT /api/v1/procurement/purchase-orders/1/lines`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "89d00b034f74e0229525ba1353fd9442",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/supplier-parts/{id}`

**Typical: 200**

Request: `PUT /api/v1/procurement/supplier-parts/1` with `If-Match: "2627"`

```json
{
  "supplierPartNumber": null,
  "moq": 1,
  "packSize": 1,
  "leadTimeDays": 35
}
```

Response: `200`

```json
{
  "id": 1,
  "supplierId": 3,
  "supplierCode": "L-JKLANH",
  "supplierName": "Lead JKLANH",
  "partId": 922883473,
  "brandCode": "TST",
  "oemPartNumber": "L-JKLANH",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 35,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2631"
}
```

**Error: 401**

Request: `PUT /api/v1/procurement/supplier-parts/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d8e6693f145d8c6c790606b13fbb90b1",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/suppliers/{id}`

**Typical: 200**

Request: `PUT /api/v1/procurement/suppliers/6` with `If-Match: "1544"`

```json
{
  "code": "T-LZOJNO",
  "name": "Renamed T-LZOJNO",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN"
}
```

Response: `200`

```json
{
  "id": 6,
  "code": "T-LZOJNO",
  "name": "Renamed T-LZOJNO",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1546"
}
```

**Error: 401**

Request: `PUT /api/v1/procurement/suppliers/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "725e6894ade02dc64cffbc80d46828b7",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/suppliers/{id}/contacts/{contactId}`

**Typical: 200**

Request: `PUT /api/v1/procurement/suppliers/3/contacts/4` with `If-Match: "2691"`

```json
{
  "fullName": "Example Contact ZZTASH",
  "jobTitle": "Key account manager",
  "email": null,
  "phone": null,
  "note": null
}
```

Response: `200`

```json
{
  "id": 4,
  "supplierId": 3,
  "fullName": "Example Contact ZZTASH",
  "jobTitle": "Key account manager",
  "email": null,
  "phone": null,
  "note": null,
  "anonymisedAt": null,
  "version": "2693",
  "masked": false
}
```

**Error: 422**

Request: `PUT /api/v1/procurement/suppliers/1/contacts/1` with `If-Match: "1452"`

```json
{
  "fullName": "Jana Testerova",
  "jobTitle": null,
  "email": null,
  "phone": null,
  "note": null
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The contact was anonymised and cannot be changed.",
  "code": "Procurement.ContactAnonymised",
  "traceId": "8ac38e11049754364f628245944f945d"
}
```

**Error: 401**

Request: `PUT /api/v1/procurement/suppliers/1/contacts/1`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "13262e4b39e03f17e98e253dcc64bf15",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/suppliers/{id}/responsibles`

**Typical: 200**

Request: `PUT /api/v1/procurement/suppliers/1/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "60aea74f-84e0-48b5-9f44-7831c63937e6",
      "role": "buyer"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "60aea74f-84e0-48b5-9f44-7831c63937e6",
    "employeeCode": "E9IOB",
    "employeeName": "Test Buyer",
    "employeeActive": true,
    "role": "BUYER",
    "roleName": "Buyer",
    "grantsScope": false
  }
]
```

**Error: 422**

Request: `PUT /api/v1/procurement/suppliers/2/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "6d221dc7-cd80-444d-bfde-d689bde61e47",
      "role": "BUYER"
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
  "detail": "Every responsible must be an active employee.",
  "code": "Procurement.UnknownEmployee",
  "traceId": "4c0230b3a69088aacf672e7b067b908f"
}
```

**Error: 400**

Request: `PUT /api/v1/procurement/suppliers/2/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "5de1e6ab-34e0-4a66-acf6-1b895a805cbb",
      "role": "KEEPER"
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
  "detail": "The role is not a role of suppliers.",
  "code": "Procurement.UnknownRole",
  "traceId": "2392d4381916d006be63ee5d4d023f62"
}
```
