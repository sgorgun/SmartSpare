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
```

The explanation shows the four demand drivers, the method and its error, and the cost against the alternative:

```bash
curl -sk -b $JAR $API/api/v1/forecasting/recommendations/$REC_ID/explanation
```

<!-- recorded: explanation -->
```http
HTTP 200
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
```

<!-- recorded: orderable-parts -->
```http
HTTP 200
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
```

The answer is `201` with the order and its `Location`. Submit it:

```bash
curl -sk -c $JAR -b $JAR -X POST $API/api/v1/procurement/purchase-orders/<order id>/submit -H "X-XSRF-TOKEN: $TOKEN"
```

<!-- recorded: submit-order -->
```http
HTTP 200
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
