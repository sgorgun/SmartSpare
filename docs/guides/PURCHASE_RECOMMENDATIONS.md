# Working with purchase recommendations

For planners and brand managers. One page: how to find, check and accept the purchases a forecast run proposes, one by one
or many at once.

## 1. Find them

Open **Forecasting → Recommendations**. The page shows open recommendations, newest first. Narrow them by kind (choose
*Purchase*), hub, part, **supplier** and **brand**. The hub and part filters apply while you type; the accept buttons wait until the
new cards are shown. The line above the cards says how many match, for example "50 shown of
730 that match".

## 2. Check one

Each card shows the four drivers of the need, the proposed quantity, the supplier and the estimated cost. **Explain
calculation** shows how the number came about. On its own a purchase can be accepted, changed (with a reason) or rejected
(with a reason).

## 3. Accept many

| You want to accept | Do this |
|---|---|
| some of the cards | tick their boxes, then **Accept the selected** |
| every card on the page | **Select all shown**, then **Accept the selected** |
| everything the filter matches, also what is not on the page | **Accept all matching the filter** |

A window then shows how many purchases, from how many suppliers and at what total cost in EUR, and what is left out. Nothing
is accepted before you confirm. Exactly what the window counted is sent, in steps of at most 100. If a recommendation changed
in the meantime, it is refused instead of accepted. Keep the page open until the result appears.

A batch leaves these out; the card or the window says why:

| Reason | What to do |
|---|---|
| a transfer | decide it on its own |
| not one of your brands | the brand's manager or a planner decides it |
| no primary supplier | give the part a primary supplier, or reject the recommendation |
| no known price in EUR | decide it on its own after checking the price |

## 4. Read the result

- **Accepted** means that your decision is recorded and awaits fulfilment. It is not an order yet. Procurement checks each
  purchase next (minimum quantity, pack size, valid price) and adds it to the draft order of that supplier and hub. The
  card then names the order.
- **Procurement can still refuse** a purchase, also after you saw "accepted". The recommendation is then open again, with the
  reason in its history.
- **Not accepted** lists every refused purchase with its reason. They are unchanged. Most often somebody else changed the
  recommendation: the list is read again when you close the window, so you can look at it and decide.
- **Result unknown** appears when the connection failed. Close the window and look at the list: what is no longer open was
  accepted. Accepting again never orders anything twice.

A draft order still has to be submitted and approved in **Procurement**, as any other.

## 5. In the KPI

KPI-04 (recommendation acceptance) counts every decision, as before. Because a batch can only accept, its card also shows the
individual decisions on their own, next to the number of purchases accepted in batches.

The API behind this page is in the [Forecasting reference](../api/reference/forecasting.md).
