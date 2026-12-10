# Integration tutorial: from a part to a submitted purchase order

One realistic workflow, step by step with `curl`. A buyer finds a spare part, checks its stock at each hub, reads what the
weekly forecast recommended for it and why, and orders it from its supplier. Every step names the permission it needs
and links its reference.

**This tutorial is a test.** `IntegrationTutorialTests` runs exactly these steps against the demo data in CI, with the
same user, paths and bodies, and checks the fields this page reads. If the API changes under the tutorial, the build
fails. The responses below come from that test's transcript, copied in by `tools/api_examples.py fill`. Ids, times and
tokens are those of the recorded run, and arrays longer than three elements show their first three.

**Before you start:** run the API and load the demo data ([getting started](getting-started.md), section 1), then:

```bash
export API=https://localhost:7080
export JAR=cookies.txt
export SMARTSPARE_PASSWORD='<demo-user-password>'   # from the Aspire dashboard; never commit it
```

## Step 1: sign in

`tomas.radzevicius` is a demo brand manager: he may read the catalogue, stock and recommendations, and create and submit
purchase orders (`Procurement.PurchaseOrder.Create`).

```bash
TOKEN=$(curl -sk -c $JAR -b $JAR $API/bff/antiforgery | jq -r .requestToken)
curl -sk -c $JAR -b $JAR -X POST $API/bff/login \
  -H "X-XSRF-TOKEN: $TOKEN" -H "Content-Type: application/json" \
  -d "{\"userName\":\"tomas.radzevicius\",\"password\":\"$SMARTSPARE_PASSWORD\",\"rememberMe\":false}"
curl -sk -b $JAR $API/bff/me
```

<!-- recorded: me -->
```http
HTTP 200

{
  "isAuthenticated": true,
  "userId": "00000000-0000-4000-8000-000000000001",
  "userName": "tomas.radzevicius",
  "roles": [
    "BRAND_MANAGER"
  ],
  "brandIds": [
    1,
    5
  ],
  "homeWarehouseIds": [],
  "permissions": [
    "Fleet.Customer.View",
    "Fleet.Machine.View",
    "Fleet.MachineModel.View"
  ]
}
```

`permissions` lists what the session may do; the web client uses it to show menus, and every endpoint checks its own
permission again on the server ([authentication](../concepts/authentication.md)).

## Step 2: a token for the writes

The antiforgery token is bound to the user, so the one from before sign-in no longer works for writes:

```bash
TOKEN=$(curl -sk -c $JAR -b $JAR $API/bff/antiforgery | jq -r .requestToken)
```

## Step 3: find the part

`GET /api/v1/inventory/parts` searches the OEM number and the description (`Inventory.Part.View`;
[reference](../reference/inventory.md)):

```bash
curl -sk -b $JAR "$API/api/v1/inventory/parts?search=CP-4821&pageSize=5"
PART_ID=$(curl -sk -b $JAR "$API/api/v1/inventory/parts?search=CP-4821&pageSize=5" | jq '.items[] | select(.oemPartNumber=="CP-4821") | .id')
```

<!-- recorded: find-part -->
```http
HTTP 200

{
  "items": [
    {
      "id": 201,
      "brandCode": "CLAAS",
      "oemPartNumber": "CP-4821",
      "description": "Heavy-duty straw chopper blade",
      "categoryName": "Straw chopper blades",
      "unitOfMeasure": "PCS",
      "unitCost": 38.5,
      "brandId": 1,
      "categoryId": 21,
      "categoryCode": "CHOPPER_BLADES",
      "uomId": 1,
      "weightKg": 0.85,
      "isConditionBased": false,
      "manufacturerId": null,
      "manufacturerCode": null,
      "isArchived": false,
      "version": "988"
    }
  ],
  "page": 1,
  "pageSize": 5,
  "totalCount": 1
}
```

## Step 4: check its stock

`GET /api/v1/inventory/parts/{id}` returns the part with its stock at every hub that holds it (`Inventory.Part.View`):

```bash
curl -sk -b $JAR $API/api/v1/inventory/parts/$PART_ID
HUB_ID=$(curl -sk -b $JAR $API/api/v1/inventory/parts/$PART_ID | jq '.stock[] | select(.warehouseCode=="PNV") | .warehouseId')
```

<!-- recorded: part-stock -->
```http
HTTP 200

{
  "id": 201,
  "brandCode": "CLAAS",
  "brandName": "Claas",
  "oemPartNumber": "CP-4821",
  "description": "Heavy-duty straw chopper blade",
  "categoryCode": "CHOPPER_BLADES",
  "categoryName": "Straw chopper blades",
  "unitOfMeasure": "PCS",
  "weightKg": 0.85,
  "unitCost": 38.5,
  "isConditionBased": false,
  "isActive": true,
  "stock": [
    {
      "warehouseId": 3,
      "warehouseCode": "KLP",
      "onHand": 26.0,
      "reserved": 0.0,
      "available": 26.0
    },
    {
      "warehouseId": 2,
      "warehouseCode": "KNS",
      "onHand": 3.0,
      "reserved": 0.0,
      "available": 3.0
    },
    {
      "warehouseId": 6,
      "warehouseCode": "MRJ",
      "onHand": 3.0,
      "reserved": 0.0,
      "available": 3.0
    }
  ]
}
```

## Step 5: read the recommendation and why

The weekly forecast run proposes transfers between hubs and purchases from suppliers. `GET /api/v1/forecasting/recommendations`
filters them by hub code and part (`Forecasting.Forecast.View`; [reference](../reference/forecasting.md)):

```bash
curl -sk -b $JAR "$API/api/v1/forecasting/recommendations?search=CP-4821&hub=PNV&take=5"
REC_ID=$(curl -sk -b $JAR "$API/api/v1/forecasting/recommendations?search=CP-4821&hub=PNV&take=5" | jq '.[0].id')
```

<!-- recorded: recommendations -->
```http
HTTP 200

[
  {
    "id": 485,
    "kind": "Transfer",
    "status": "Accepted",
    "createdAt": "2026-12-10T17:00:52.493996+00:00",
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
    "version": "2016"
  }
]
```

The explanation shows the four demand drivers, the method and its error, and the cost against the alternative:

```bash
curl -sk -b $JAR $API/api/v1/forecasting/recommendations/$REC_ID/explanation
```

<!-- recorded: explanation -->
```http
HTTP 200

{
  "id": 485,
  "kind": "Transfer",
  "status": "Accepted",
  "createdAt": "2026-12-10T17:00:52.493996+00:00",
  "runId": 1,
  "modelVersion": "v1.1",
  "hub": "PNV",
  "partId": 201,
  "oemPartNumber": "CP-4821",
  "description": "Heavy-duty straw chopper blade",
  "brand": "CLAAS",
  "drivers": [
    {
      "code": "a",
      "name": "Base demand over the review period",
      "quantity": 2.318,
      "sharePercent": 13.2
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
      "quantity": 11.258,
      "sharePercent": 64.1
    }
  ],
  "totalRequirement": 17.576,
  "available": 6.0,
  "inTransit": 0.0,
  "netPosition": -11.576,
  "shortage": 12.0,
  "recommendedQuantity": 12.0,
  "method": {
    "method": "croston",
    "demandClass": "LUMPY",
    "gatePassed": false,
    "seriesValidationRmsse": 1.1899,
    "classRmsse": 0.6664,
    "runnerUp": "fasttree",
    "runnerUpRmsse": 0.6216,
    "bestBenchmark": "ses",
    "bestBenchmarkRmsse": 0.6447
  },
  "policy": {
    "leadTimeWeeks": 4.857,
    "leadTimeSource": "supplier",
    "z": 1.645,
    "reviewWeeks": 1,
    "sigma": 6.614,
    "safetyStockSource": "planner"
  },
  "forecast": [
    {
      "weekStart": "2026-12-07",
      "base": 2.318,
      "maintenance": 0.0,
      "total": 2.318,
      "lower": 0.794,
      "upper": 4.621
    },
    {
      "weekStart": "2026-12-14",
      "base": 2.318,
      "maintenance": 0.0,
      "total": 2.318,
      "lower": 0.794,
      "upper": 4.621
    },
    {
      "weekStart": "2026-12-21",
      "base": 2.318,
      "maintenance": 0.0,
      "total": 2.318,
      "lower": 0.794,
      "upper": 4.621
    }
  ],
  "history": [
    {
      "weekStart": "2026-06-22",
      "quantity": 8.0
    },
    {
      "weekStart": "2026-06-29",
      "quantity": 8.0
    },
    {
      "weekStart": "2026-07-20",
      "quantity": 16.0
    }
  ],
  "maintenance": [],
  "source": {
    "donorHub": "KLP",
    "transitHours": 18.0,
    "supplierId": null,
    "noSupplier": false,
    "moq": null,
    "packSize": null,
    "unitPriceEur": null,
    "estimatedCostEur": 45.0,
    "alternativeCostEur": 462.0,
    "savingEur": 417.0
  },
  "finalQuantity": 12.0,
  "decisionReason": null,
  "decidedAt": "2026-12-10T17:00:52.773287+00:00",
  "transferOrderId": 1,
  "purchaseOrderId": null,
  "awaitingFulfilment": false,
  "version": "2016"
}
```

A planner decides an open recommendation with `POST .../accept`, `.../override` or `.../reject` and the explanation's
`version` as `If-Match` (`Forecasting.Recommendation.Decide`); accepting a purchase drafts it into the supplier's order
asynchronously. This tutorial orders by hand instead, so it reads the recommendation without deciding it.

## Step 6: find the supplier and its terms

`GET /api/v1/procurement/parts/{partId}/suppliers` lists the part's suppliers, with the primary one marked
(`Procurement.Supplier.View`). `GET /api/v1/procurement/suppliers/{id}/orderable-parts` gives the price a new line gets
today, the minimum order quantity and the pack size (`Procurement.PurchaseOrder.Create`;
[reference](../reference/procurement.md)):

```bash
curl -sk -b $JAR $API/api/v1/procurement/parts/$PART_ID/suppliers
SUPPLIER_ID=$(curl -sk -b $JAR $API/api/v1/procurement/parts/$PART_ID/suppliers | jq '([.[] | select(.isPrimary)] + .)[0].supplierId')
curl -sk -b $JAR $API/api/v1/procurement/suppliers/$SUPPLIER_ID/orderable-parts | jq ".[] | select(.partId==$PART_ID)"
```

<!-- recorded: part-suppliers -->
```http
HTTP 200

[
  {
    "id": 34,
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "partId": 201,
    "brandCode": "CLAAS",
    "oemPartNumber": "CP-4821",
    "partDescription": "Heavy-duty straw chopper blade",
    "supplierPartNumber": "CP-4821",
    "moq": 2.0,
    "packSize": 2.0,
    "leadTimeDays": 34,
    "isPrimary": true,
    "isArchived": false,
    "priceToday": 38.5,
    "priceCurrency": "EUR",
    "version": "988"
  },
  {
    "id": 293,
    "supplierId": 7,
    "supplierCode": "BALTIC-AP",
    "supplierName": "Baltic Agro Parts UAB (demo)",
    "partId": 201,
    "brandCode": "CLAAS",
    "oemPartNumber": "CP-4821",
    "partDescription": "Heavy-duty straw chopper blade",
    "supplierPartNumber": "BAP-201",
    "moq": 5.0,
    "packSize": 5.0,
    "leadTimeDays": 12,
    "isPrimary": false,
    "isArchived": false,
    "priceToday": 34.65,
    "priceCurrency": "EUR",
    "version": "988"
  }
]
```

<!-- recorded: orderable-parts -->
```http
HTTP 200

[
  {
    "partId": 206,
    "brandCode": "CLAAS",
    "oemPartNumber": "0001970050",
    "description": "Engine oil 15W-40 CLAAS AGRIMOT",
    "supplierPartNumber": "0001970050",
    "moq": 20.0,
    "packSize": 20.0,
    "unitPrice": 6.2,
    "currencyCode": "EUR",
    "leadTimeDays": 39,
    "isPrimary": true
  },
  {
    "partId": 207,
    "brandCode": "CLAAS",
    "oemPartNumber": "0001970120",
    "description": "Transmission oil CLAAS AGRIGEAR",
    "supplierPartNumber": "0001970120",
    "moq": 20.0,
    "packSize": 20.0,
    "unitPrice": 7.4,
    "currencyCode": "EUR",
    "leadTimeDays": 40,
    "isPrimary": true
  },
  {
    "partId": 205,
    "brandCode": "CLAAS",
    "oemPartNumber": "0006673220",
    "description": "Drive belt threshing drum LEXION",
    "supplierPartNumber": "0006673220",
    "moq": 1.0,
    "packSize": 1.0,
    "unitPrice": 186.0,
    "currencyCode": "EUR",
    "leadTimeDays": 38,
    "isPrimary": true
  }
]
```

A line's quantity must be at least the minimum (`moq`) and a whole number of packs (`packSize`); the test orders the
larger of the two.

## Step 7: create and submit the purchase order

Create a draft for the supplier and the receiving hub with one line (`Procurement.PurchaseOrder.Create`). The price comes
from the supplier's price list; the currency is the supplier's:

```bash
curl -sk -c $JAR -b $JAR -X POST $API/api/v1/procurement/purchase-orders \
  -H "X-XSRF-TOKEN: $TOKEN" -H "Content-Type: application/json" \
  -d "{\"supplierId\":$SUPPLIER_ID,\"warehouseId\":$HUB_ID,\"isUrgent\":false,\"lines\":[{\"partId\":$PART_ID,\"quantity\":<quantity>}]}"
```

<!-- recorded: create-order -->
```http
HTTP 201
Location: /api/v1/procurement/purchase-orders/46

{
  "order": {
    "id": 46,
    "number": "PO-2026-000046",
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "warehouseId": 5,
    "warehouseCode": "PNV",
    "status": "draft",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 77.0,
    "expectedArrivalDate": null,
    "createdAt": "2026-12-10T17:01:06.493303+00:00",
    "submittedAt": null,
    "approvalRequired": null,
    "releaseKind": null,
    "releasedAt": null,
    "releaseNote": null,
    "version": "2536"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 251,
      "partId": 201,
      "brandCode": "CLAAS",
      "oemPartNumber": "CP-4821",
      "description": "Heavy-duty straw chopper blade",
      "quantity": 2.0,
      "unitPrice": 38.5,
      "lineAmount": 77.0,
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

The answer is `201` with the order and its `Location`. Submit it:

```bash
curl -sk -c $JAR -b $JAR -X POST $API/api/v1/procurement/purchase-orders/<order id>/submit -H "X-XSRF-TOKEN: $TOKEN"
```

<!-- recorded: submit-order -->
```http
HTTP 200

{
  "order": {
    "id": 46,
    "number": "PO-2026-000046",
    "supplierId": 1,
    "supplierCode": "CLAAS-PL",
    "supplierName": "CLAAS Parts Logistics (demo)",
    "warehouseId": 5,
    "warehouseCode": "PNV",
    "status": "approved",
    "isUrgent": false,
    "currencyCode": "EUR",
    "totalAmount": 77.0,
    "expectedArrivalDate": "2027-01-13",
    "createdAt": "2026-12-10T17:01:06.493303+00:00",
    "submittedAt": "2026-12-10T17:01:06.880499+00:00",
    "approvalRequired": false,
    "releaseKind": "AUTO_BELOW_THRESHOLD",
    "releasedAt": "2026-12-10T17:01:06.880499+00:00",
    "releaseNote": "Released automatically: below the EUR threshold",
    "version": "2537"
  },
  "urgentReason": null,
  "lines": [
    {
      "id": 251,
      "partId": 201,
      "brandCode": "CLAAS",
      "oemPartNumber": "CP-4821",
      "description": "Heavy-duty straw chopper blade",
      "quantity": 2.0,
      "unitPrice": 38.5,
      "lineAmount": 77.0,
      "receivedQty": 0.0
    }
  ],
  "allowedActions": [
    "returnToDraft",
    "export",
    "cancel"
  ],
  "priceChanges": [],
  "approveBlockedBy": null
}
```

Submit decides whether the order needs approval. At or below its currency's approval threshold it is released at once
(`approved`, `releaseKind` `AUTO_BELOW_THRESHOLD`). Above it, it waits as `pendingApproval` until a colleague other than its
author approves it (the four-eyes rule; `POST .../approve` with `If-Match`, `Procurement.PurchaseOrder.Approve`).

## Step 8: an edge case: submitting twice

Submit is a state transition, so a repeat is refused rather than repeated: the order is no longer a draft.

```bash
curl -sk -c $JAR -b $JAR -X POST $API/api/v1/procurement/purchase-orders/<order id>/submit -H "X-XSRF-TOKEN: $TOKEN"
```

<!-- recorded: submit-again -->
```http
HTTP 409

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "A purchase order that is approved cannot be changed; only a draft can.",
  "code": "SS300",
  "traceId": "a7cdd6897636153fef40e29fd2f5220a"
}
```

The `code` `SS300` is the database's refusal of a step the order's status does not allow
([errors](../concepts/errors.md)). A client that is unsure whether its submit arrived reads the order again
(`GET /api/v1/procurement/purchase-orders/{id}`) instead of guessing.

## Step 9: sign out

```bash
curl -sk -c $JAR -b $JAR -X POST $API/bff/logout -H "X-XSRF-TOKEN: $TOKEN"
```

## What happens next, outside this tutorial

A released order is exported to the supplier (`POST .../export`, then `GET .../export.csv`), and the goods are received
against it at the hub (`POST /api/v1/procurement/goods-receipts`). The receipt reaches Inventory's stock as an event.
These steps are in the [procurement reference](../reference/procurement.md).
