# Examples: procurement

Real exchanges of the `procurement` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/procurement.md).

## `DELETE /api/v1/procurement/approval-thresholds/{currency}`

**Typical: 204**

Request: `DELETE /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1720"`

Response: `204`, no body

**Error: 404**

Request: `DELETE /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1720"`

Response: `404`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.5",
  "title": "Resource not found",
  "status": 404,
  "detail": "The currency has no approval threshold, so every order in it needs approval.",
  "code": "Procurement.ApprovalThresholdNotFound",
  "traceId": "c031b584c9cf0e1fb912f9109dec8892"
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
  "traceId": "da134e7cd5ea2a7cfd29faf0a691274a",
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
  "traceId": "fa5f7a2719ece82009f772f96364cde6",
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
      "receivedAt": "2026-12-10T16:07:35.592903+00:00",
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
      "receivedAt": "2026-12-10T16:07:35.592903+00:00",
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
  "traceId": "b475b744aefe85db2b46e8a467ad9e6f",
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
    "partId": -1253795,
    "oemPartNumber": "POE2A296-OIL",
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
  "traceId": "b366c7085e037945ed96741850fbdda3",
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
    "receivedAt": "2026-12-10T16:07:35.592903+00:00",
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
  "traceId": "956a30a9a20a3a3e66f9e4e35e25d06d",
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
  "traceId": "4b3fdc2d2955919ac486530313c4ad61",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/parts/{partId}/suppliers`

**Typical: 200**

Request: `GET /api/v1/procurement/parts/917283010/suppliers`

Response: `200`

```json
[
  {
    "id": 6,
    "supplierId": 10,
    "supplierCode": "B-ILIMWG",
    "supplierName": "Second ILIMWG",
    "partId": 917283010,
    "brandCode": "TST",
    "oemPartNumber": "P-ILIMWG",
    "partDescription": "Test part",
    "supplierPartNumber": null,
    "moq": 4.0,
    "packSize": 2.0,
    "leadTimeDays": 14,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": null,
    "priceCurrency": null,
    "version": "2427"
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
  "traceId": "a02d3716af7aca5fe6a06df3c7c53a02",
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
      "supplierCode": "E-POBD7E78",
      "supplierName": "Euro POBD7E78",
      "warehouseId": 3,
      "warehouseCode": "",
      "status": "draft",
      "isUrgent": false,
      "currencyCode": "EUR",
      "totalAmount": 920.0,
      "expectedArrivalDate": null,
      "createdAt": "2026-12-10T16:08:17.430149+00:00",
      "submittedAt": null,
      "approvalRequired": null,
      "releaseKind": null,
      "releasedAt": null,
      "releaseNote": null,
      "version": "1892"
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
  "traceId": "e93debed1a6d7a710ff8615355a388f5",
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
    "supplierCode": "E-PO8D6DC7",
    "supplierName": "Euro PO8D6DC7",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "pendingApproval",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 9200.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:08:01.899738+00:00",
    "submittedAt": "2026-12-10T16:08:01.933695+00:00",
    "approvalRequired": true,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1637"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 7,
      "partId": -1046862,
      "brandCode": "JD",
      "oemPartNumber": "PO8D6DC7-OIL",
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
  "traceId": "fcf42397a4b1f25e0fc7aaceeddf4bc0",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/purchase-orders/{id}/export.csv`

**Typical: 200**

Request: `GET /api/v1/procurement/purchase-orders/20/export.csv`

Response: `200`

```csv
﻿order_number,supplier_code,supplier_part_number,oem_part_number,description,quantity,unit_price,currency,line_amount,expected_date
PO-2026-000019,E-PO0E0324,SUP-PO0E0324,PO0E0324-OIL,Engine oil,20,46.00,EUR,920.00,2026-12-24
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
  "traceId": "7bf3655fe0f86b51eb1fa15d2a319552"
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
  "traceId": "0ed8c1647a68edc75d9bf988c3ed79e0",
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
      "at": "2026-12-10T16:07:54.613352+00:00",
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
      "at": "2026-12-10T16:07:54.54679+00:00",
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
          "to": "2026-12-10T16:07:54.513831+00:00"
        }
      ],
      "reason": null
    },
    {
      "at": "2026-12-10T16:07:54.544764+00:00",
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
          "to": "2026-12-10T16:07:54.513831+00:00"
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
  "traceId": "ed13d332c90d338bace36c74576ad4ca"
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
  "traceId": "47023d40f3f06ec45dddb102f3199d75",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-parts/csv`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-parts/csv`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary,supplier_part_number
A-CLPTMX,TST,P-CLPTMX,10,5,28,true,SP-1
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-parts/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "d8d4bca77d4a36a04bd06aeae879ad56",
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
  "traceId": "708acf7869599a9be7027179ac961801",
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
  "traceId": "ac6c71db9ef711840244daf54a913f34",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/supplier-prices/csv`

**Typical: 200**

Request: `GET /api/v1/procurement/supplier-prices/csv`

Response: `200`

```csv
﻿supplier_code,brand_code,oem_part_number,valid_from,unit_price,currency_code
A-CLPTMX,TST,P-CLPTMX,2026-12-10,7.50,EUR
```

**Error: 401**

Request: `GET /api/v1/procurement/supplier-prices/csv`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "247def612085fabb160acbc2c2787062",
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
  "traceId": "7bb0650e789d0b19d139ae17b5799cbf",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers?search=A-HLPDVU`

Response: `200`

```json
{
  "items": [
    {
      "id": 3,
      "code": "A-HLPDVU",
      "name": "First HLPDVU",
      "countryCode": "DE",
      "orderEmail": null,
      "defaultLeadTimeDays": 20,
      "currencyCode": "EUR",
      "isArchived": false,
      "version": "1713"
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
  "traceId": "d557de04775c39c6de25f3298780480e",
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
  "traceId": "6252a24349937a6b7081be88049da6e7",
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
  "traceId": "ff1938900cb658868c7d5d5db937f40a",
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
  "traceId": "2639710ca0387c09e81f8d15a21a50d9",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/procurement/suppliers/{id}`

**Typical: 200**

Request: `GET /api/v1/procurement/suppliers/5`

Response: `200` with `ETag: "1481"`

```json
{
  "id": 5,
  "code": "T-SJTLYF",
  "name": "Supplier T-SJTLYF",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1481"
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
  "traceId": "d2ccfad376a6567bdaf47f2ede9f8741",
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
    "version": "1462",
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
  "traceId": "a13644568cc0903646ead4b6654e4a20",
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
      "at": "2026-12-10T16:07:35.629332+00:00",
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
  "traceId": "742e7cd34389cc4cff91b9b7781f8b9a",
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
    "partId": -1494360,
    "brandCode": "JD",
    "oemPartNumber": "PO5882CB-OIL",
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
  "traceId": "42bae649a8dc1d4c5a4b93433b004596"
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
  "traceId": "b4d2c128b72a82ee75877fb1b61bfc70",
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
  "traceId": "ec8b9b2f296a6c715eead43593ca5c62",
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
  "traceId": "f473d3b5769e2116ec703acd7648ccc7",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/goods-receipts`

**Typical: 201**

Request: `POST /api/v1/procurement/goods-receipts`

```json
{
  "supplierId": 55,
  "warehouseId": 3,
  "deliveryNote": null,
  "lines": [
    {
      "purchaseOrderLineId": 28,
      "quantity": 5
    }
  ]
}
```

Response: `201` with `Location: /api/v1/procurement/goods-receipts/5`

```json
{
  "receipt": {
    "id": 5,
    "number": "GR-2026-000005",
    "supplierId": 55,
    "supplierCode": "E-PO6A7880",
    "warehouseId": 3,
    "warehouseCode": "",
    "deliveryNote": null,
    "receivedAt": "2026-12-10T16:08:39.73875+00:00",
    "lineCount": 1
  },
  "lines": [
    {
      "id": 5,
      "purchaseOrderLineId": 28,
      "orderNumber": "PO-2026-000024",
      "partId": -1849475,
      "oemPartNumber": "PO6A7880-OIL",
      "quantity": 5.0,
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
  "detail": "Part PO43469D-OIL: 21 exceeds the open quantity 20 of purchase order PO-2026-000023; an over-receipt is refused.",
  "code": "SS403",
  "traceId": "ba6c33ec55b9137bce9ff5d824bb5261"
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
  "traceId": "a536406cdd058578e2d10269fd1277a0"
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
      "partId": -2281422,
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
    "supplierCode": "Z-POC6D2D9",
    "supplierName": "Zloty POC6D2D9",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "PLN",
    "totalAmount": 3.1,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:08:41.200904+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "2257"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 29,
      "partId": -2281422,
      "brandCode": "JD",
      "oemPartNumber": "POC6D2D9-FLT",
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
  "detail": "The supplier Z-PO3706CB is archived and cannot be chosen.",
  "code": "SS500",
  "traceId": "b9d94a9f5543a643c45f0551232535f9"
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
  "traceId": "cfad114dc9c022710d079dbf98cd7a77",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/approve`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/6/approve` with `If-Match: "1637"`

Response: `200`

```json
{
  "order": {
    "id": 6,
    "number": "PO-2026-000006",
    "supplierId": 17,
    "supplierCode": "E-PO8D6DC7",
    "supplierName": "Euro PO8D6DC7",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "approved",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 9200.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:08:01.899738+00:00",
    "submittedAt": "2026-12-10T16:08:01.933695+00:00",
    "approvalRequired": true,
    "releaseKind": "APPROVED",
    "releasedAt": "2026-12-10T16:08:01.984012+00:00",
    "releaseNote": "Released by approval",
    "version": "1639"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 7,
      "partId": -1046862,
      "brandCode": "JD",
      "oemPartNumber": "PO8D6DC7-OIL",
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

Request: `POST /api/v1/procurement/purchase-orders/6/approve` with `If-Match: "1637"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "d31f5fa81771bf165345a2b13c5b3622"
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
  "traceId": "415d2fb07b4faf114f255765a9d5f25e"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/cancel`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/12/cancel` with `If-Match: "1843"`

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
    "supplierCode": "E-PO449601",
    "supplierName": "Euro PO449601",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "cancelled",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:08:15.686644+00:00",
    "submittedAt": "2026-12-10T16:08:15.716432+00:00",
    "approvalRequired": false,
    "releaseKind": "AUTO_BELOW_THRESHOLD",
    "releasedAt": "2026-12-10T16:08:15.716432+00:00",
    "releaseNote": "Released automatically: below the EUR threshold",
    "version": "1845"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 13,
      "partId": -1189780,
      "brandCode": "JD",
      "oemPartNumber": "PO449601-OIL",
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

Request: `POST /api/v1/procurement/purchase-orders/10/cancel` with `If-Match: "1788"`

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
  "traceId": "c76fdd0a8336907c72a8492220e544c4"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/purchase-orders/16/cancel` with `If-Match: "1940"`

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
  "traceId": "a1df79edde063c480637b77453265113"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/export`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/10/export` with `If-Match: "1786"`

Response: `200`

```json
{
  "order": {
    "id": 10,
    "number": "PO-2026-000010",
    "supplierId": 25,
    "supplierCode": "E-POFC0A00",
    "supplierName": "Euro POFC0A00",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "exported",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": "2026-12-24",
    "createdAt": "2026-12-10T16:08:11.59136+00:00",
    "submittedAt": "2026-12-10T16:08:11.628753+00:00",
    "approvalRequired": false,
    "releaseKind": "AUTO_BELOW_THRESHOLD",
    "releasedAt": "2026-12-10T16:08:11.628753+00:00",
    "releaseNote": "Released automatically: below the EUR threshold",
    "version": "1788"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 11,
      "partId": -1444069,
      "brandCode": "JD",
      "oemPartNumber": "POFC0A00-OIL",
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
  "traceId": "d0dca2ba02c17a95d243da3fb67a824b",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/refresh-prices`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/2/refresh-prices` with `If-Match: "1559"`

Response: `200`

```json
{
  "order": {
    "id": 2,
    "number": "PO-2026-000002",
    "supplierId": 9,
    "supplierCode": "E-PO0B7728",
    "supplierName": "Euro PO0B7728",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 1000.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:07:53.975115+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1562"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 1,
      "partId": -1268402,
      "brandCode": "JD",
      "oemPartNumber": "PO0B7728-OIL",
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
  "traceId": "26fafae14933b2ae7f580cd2022bddbe",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/purchase-orders/{id}/return-to-draft`

**Typical: 200**

Request: `POST /api/v1/procurement/purchase-orders/13/return-to-draft` with `If-Match: "1849"`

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
    "supplierCode": "E-PO449601",
    "supplierName": "Euro PO449601",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 920.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:08:15.744279+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1851"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 14,
      "partId": -1189780,
      "brandCode": "JD",
      "oemPartNumber": "PO449601-OIL",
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

Request: `POST /api/v1/procurement/purchase-orders/18/return-to-draft` with `If-Match: "2023"`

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
  "traceId": "acc9dc203910f267c09d2ab48b726991"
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
  "traceId": "4048bdf4793bccb642a94048f7bf07ad",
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
    "supplierCode": "Z-POC6D2D9",
    "supplierName": "Zloty POC6D2D9",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "pendingApproval",
    "isUrgent": false,
    "currencyCode": "PLN",
    "totalAmount": 3.1,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:08:41.200904+00:00",
    "submittedAt": "2026-12-10T16:08:41.245372+00:00",
    "approvalRequired": true,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "2258"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 29,
      "partId": -2281422,
      "brandCode": "JD",
      "oemPartNumber": "POC6D2D9-FLT",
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
  "traceId": "0d9d32cc3fbd18e7605f0346addca16a"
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
  "traceId": "1868f2b7c91a2aeef7c7016f3ae6ba8b",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/csv`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/csv?dryRun=false`

```text
--d9860dd9-49d5-499f-b2e2-9d4329a2bd41
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=import.csv; filename*=utf-8''import.csv

supplier_code,brand_code,oem_part_number,moq,pack_size,lead_time_days,primary
B-ILIMWG,TST,P-ILIMWG,4,2,14,true

--d9860dd9-49d5-499f-b2e2-9d4329a2bd41--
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
--b3884110-d480-4abd-99a2-64349231188c
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--b3884110-d480-4abd-99a2-64349231188c--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b1a35288c6fa78f6da4ecaeb76e76b9a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/1/archive` with `If-Match: "2586"`

Response: `200`

```json
{
  "id": 1,
  "supplierId": 3,
  "supplierCode": "L-JMJFDF",
  "supplierName": "Lead JMJFDF",
  "partId": 927011408,
  "brandCode": "TST",
  "oemPartNumber": "L-JMJFDF",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 35,
  "isPrimary": false,
  "isArchived": true,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2590"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/supplier-parts/4/archive` with `If-Match: "1746"`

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
  "traceId": "a595791a907fd03601b4daf9a8c5d9b3"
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
  "traceId": "1b7722a3abf81fa43458382b730b39eb",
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
  "traceId": "00f2bb75434887134c4de6764cf99b4c"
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
  "traceId": "3a97fde7be26709ea3b02a5f4bbaea14"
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
  "traceId": "476b5ec40f1bd84515b4e813e55b0190"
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
  "traceId": "0fbf1474f7f45f6a32d09f1de07a2ebc",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/primary`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-parts/3/primary` with `If-Match: "1726"`

Response: `200`

```json
{
  "id": 3,
  "supplierId": 4,
  "supplierCode": "B-HLPDVU",
  "supplierName": "Second HLPDVU",
  "partId": 902466212,
  "brandCode": "TST",
  "oemPartNumber": "P-HLPDVU",
  "partDescription": "Test part",
  "supplierPartNumber": "SP-B",
  "moq": 10.0,
  "packSize": 5.0,
  "leadTimeDays": 28,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "1728"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/supplier-parts/4/primary` with `If-Match: "1750"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "An archived part supplier cannot be the primary supplier; restore it first.",
  "code": "SS500",
  "traceId": "8637a4625ae5af48cce0b98aa7d29912"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/supplier-parts/5/primary` with `If-Match: "1782"`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "29133a0151ae836cfb0ea15a5b2d40c8",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/supplier-parts/{id}/restore`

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
  "traceId": "74fe46ccc34e73072b1a7d09b658fa4e",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/supplier-prices/csv`

**Typical: 200**

Request: `POST /api/v1/procurement/supplier-prices/csv?dryRun=false`

```text
--6ea3acd2-a860-4a74-a8cc-441851687999
Content-Type: text/csv
Content-Disposition: form-data; name=file; filename=import.csv; filename*=utf-8''import.csv

supplier_code,brand_code,oem_part_number,valid_from,unit_price
B-ILIMWG,TST,P-ILIMWG,2026-12-10,18.40

--6ea3acd2-a860-4a74-a8cc-441851687999--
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
--f4a5e01e-37fe-4a5a-a1f1-0e43cdb1ddee
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--f4a5e01e-37fe-4a5a-a1f1-0e43cdb1ddee--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6958aacb8afd4bc19c103e5a4c7a2fa7",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-JIFHHB",
  "name": "Supplier T-JIFHHB",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN"
}
```

Response: `201` with `Location: /api/v1/procurement/suppliers/1`, `ETag: "1441"`

```json
{
  "id": 1,
  "code": "T-JIFHHB",
  "name": "Supplier T-JIFHHB",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 21,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1441"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-OKTSLD",
  "name": "Supplier T-OKTSLD",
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
  "traceId": "d3298ca63821644ba1e3f8f42e1e7305"
}
```

**Error: 403**

Request: `POST /api/v1/procurement/suppliers`

```json
{
  "code": "T-SJTLYFX",
  "name": "Supplier T-SJTLYF",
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
  "traceId": "60ca83f3c55726c31a6f567a86b86911",
  "code": "SS-AUTH-004"
}
```

## `POST /api/v1/procurement/suppliers/csv`

**Error: 401**

Request: `POST /api/v1/procurement/suppliers/csv`

```text
--31ffafc4-c64d-4af4-b7cd-d06066898863
Content-Type: text/plain; charset=utf-8
Content-Disposition: form-data; name=file; filename=empty.csv; filename*=utf-8''empty.csv

code
--31ffafc4-c64d-4af4-b7cd-d06066898863--
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "86968a75ed022666252c3aa01b55953b",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/6/archive` with `If-Match: "1496"`

Response: `200`

```json
{
  "id": 6,
  "code": "T-MAAWZV",
  "name": "Renamed T-MAAWZV",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": true,
  "version": "1498"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/suppliers/3/archive` with `If-Match: "1451"`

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
  "traceId": "f65885c18963abca5fb9a85fbd98ea39"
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
  "traceId": "6a33782725bd901ae2cc50da15483f0c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/contacts`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers/1/contacts`

```json
{
  "fullName": "Jana Testerova",
  "jobTitle": "Buyer",
  "email": "jana.testerova@supplier.example",
  "phone": "+420 600 000 000",
  "note": "Prefers e-mail"
}
```

Response: `201` with `Location: /api/v1/procurement/suppliers/1/contacts/1`

```json
{
  "id": 1,
  "supplierId": 1,
  "fullName": "Jana Testerova",
  "jobTitle": "Buyer",
  "email": "jana.testerova@supplier.example",
  "phone": "+420 600 000 000",
  "note": "Prefers e-mail",
  "anonymisedAt": null,
  "version": "1443",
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
  "traceId": "a43bb55b431ce41f3a1bb958e4e83877",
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
  "anonymisedAt": "2026-12-10T16:07:37.740695+00:00",
  "version": "1444",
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
  "traceId": "83846de3162d8804ce4084fbdd984637",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/procurement/suppliers/{id}/parts`

**Typical: 201**

Request: `POST /api/v1/procurement/suppliers/3/parts`

```json
{
  "partId": 927011408,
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
  "supplierCode": "L-JMJFDF",
  "supplierName": "Lead JMJFDF",
  "partId": 927011408,
  "brandCode": "TST",
  "oemPartNumber": "L-JMJFDF",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 21,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2582"
}
```

**Error: 422**

Request: `POST /api/v1/procurement/suppliers/7/parts`

```json
{
  "partId": 901496548,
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
  "traceId": "2ac2fbd0d5ad7994ee25ad0c6da3bdf5"
}
```

**Error: 409**

Request: `POST /api/v1/procurement/suppliers/7/parts`

```json
{
  "partId": 901496549,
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
  "traceId": "e555b9e8e2ee8fd1904ab9cb3e1ae219"
}
```

## `POST /api/v1/procurement/suppliers/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/procurement/suppliers/6/restore` with `If-Match: "1498"`

Response: `200`

```json
{
  "id": 6,
  "code": "T-MAAWZV",
  "name": "Renamed T-MAAWZV",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1500"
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
  "traceId": "96e8bc42090c27ea1b541fbfaf1b616a",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/approval-thresholds/{currency}`

**Typical: 200**

Request: `PUT /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1718"`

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
  "version": "1720"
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
  "traceId": "0e3aeeb58a046d7051a3f717825b37c3"
}
```

**Error: 409**

Request: `PUT /api/v1/procurement/approval-thresholds/CHF` with `If-Match: "1718"`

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
  "traceId": "98c5236f774fb07ef21ccbac997d143f"
}
```

## `PUT /api/v1/procurement/lead-time-policy`

**Typical: 200**

Request: `PUT /api/v1/procurement/lead-time-policy` with `If-Match: "2593"`

```json
{
  "defaultLeadTimeDays": 45
}
```

Response: `200`

```json
{
  "defaultLeadTimeDays": 45,
  "version": "2596"
}
```

**Error: 400**

Request: `PUT /api/v1/procurement/lead-time-policy` with `If-Match: "2593"`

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
  "traceId": "0dd5a0405180c49c48320989973c945a"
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
  "traceId": "cc8e542e3356f6f3d9fb79c4233d5a4c",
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
      "partId": -1282253,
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
    "supplierCode": "E-PO5724AD",
    "supplierName": "Euro PO5724AD",
    "warehouseId": 3,
    "warehouseCode": "",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 1840.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T16:07:58.251152+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "1600"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 4,
      "partId": -1282253,
      "brandCode": "JD",
      "oemPartNumber": "PO5724AD-OIL",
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
      "partId": -1807097,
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
  "traceId": "fc735c765542521f4ce18d4c96c9bfe7"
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
  "traceId": "a63f47ca97589c1220ecc4ffb1962ce7",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/supplier-parts/{id}`

**Typical: 200**

Request: `PUT /api/v1/procurement/supplier-parts/1` with `If-Match: "2582"`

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
  "supplierCode": "L-JMJFDF",
  "supplierName": "Lead JMJFDF",
  "partId": 927011408,
  "brandCode": "TST",
  "oemPartNumber": "L-JMJFDF",
  "partDescription": "Test part",
  "supplierPartNumber": null,
  "moq": 1.0,
  "packSize": 1.0,
  "leadTimeDays": 35,
  "isPrimary": true,
  "isArchived": false,
  "priceToday": null,
  "priceCurrency": null,
  "version": "2586"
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
  "traceId": "d76166322f2394199e3eaaa139d3b839",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/suppliers/{id}`

**Typical: 200**

Request: `PUT /api/v1/procurement/suppliers/6` with `If-Match: "1494"`

```json
{
  "code": "T-MAAWZV",
  "name": "Renamed T-MAAWZV",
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
  "code": "T-MAAWZV",
  "name": "Renamed T-MAAWZV",
  "countryCode": "PL",
  "orderEmail": "orders@test-supplier.example",
  "defaultLeadTimeDays": 14,
  "currencyCode": "PLN",
  "isArchived": false,
  "version": "1496"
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
  "traceId": "99b4753d2a5f0d2c6dad61dfa690c035",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/procurement/suppliers/{id}/contacts/{contactId}`

**Error: 422**

Request: `PUT /api/v1/procurement/suppliers/1/contacts/1` with `If-Match: "1444"`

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
  "traceId": "400cb933ec1960385b832774a449d550"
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
  "traceId": "4eaa0a800931c9ec0a62735906095b91",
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
      "employeeId": "5608109e-8bef-4885-b99a-3096c2309a30",
      "role": "buyer"
    }
  ]
}
```

Response: `200`

```json
[
  {
    "employeeId": "5608109e-8bef-4885-b99a-3096c2309a30",
    "employeeCode": "E9NQP",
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
      "employeeId": "ffd536a5-2c9f-4ab0-b653-ea9b5aff4452",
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
  "traceId": "2695d68d3ae7df4a28728762b0963a42"
}
```

**Error: 400**

Request: `PUT /api/v1/procurement/suppliers/2/responsibles`

```json
{
  "responsibles": [
    {
      "employeeId": "890b12c9-19ef-4f20-a999-d1a2bdd9014c",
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
  "traceId": "a4c62be941e92b6e05d5543d2815e61d"
}
```
