# ADR 0031: Goods receipt as a final document

- Status: Accepted
- Date: 2026-11-30
- Relates to: [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) sections 4.2, 5.2, 5.3 and 14.15 (PRs 7q1, 7q2), [ADR 0003](0003-module-boundaries-and-integration-events.md), [ADR 0029](0029-warehouse-copies-and-fleet-hub-references.md) amendment 4, [ADR 0030](0030-supplier-prices-currency-and-lead-times.md), MODULE_MAPPING X12

## Context

Until stage 7, a purchase-order line was received by `procurement.receive_purchase_order_line`, which updated the line and wrote Inventory's stock ledger directly, a cross-module write (X12). Stage 7 makes the goods receipt a document of its own in Procurement (`GR-YYYY-NNNNNN`), with Inventory posting the stock from an event. The product owner set the rules on 30 November 2026:

1. A receipt quantity never exceeds the open quantity of its line; an over-receipt is refused unless a tolerance is decided.
2. Nothing is received against a cancelled order or one returned to draft.
3. One receipt line gives exactly one `RECEIPT_PO` movement, enforced by the database, not only by the inbox.
4. Partial receipts reduce the open quantity; the order becomes partially received, then received.
5. A posted goods receipt is final.

## Decision

1. **One write path.** `procurement.post_goods_receipt(supplier, warehouse, delivery note, purchase-order lines, quantities)` (SECURITY DEFINER) creates the document and its lines and posts them in one transaction. It requires `Procurement.PurchaseOrder.Receive` and the hub (`util.require_hub`, SS302), so a keeper receives only at the own hub. The application roles have no INSERT, UPDATE or DELETE on `procurement.goods_receipt` or its lines. The API checks the same rules first, as pure decisions (`GoodsReceiptRules`).
2. **Receivable lines.** Every line belongs to a released, exported or partially received order of the receipt's supplier and hub. A draft (including one returned to draft), pending, received or cancelled order is refused (SS300). The function locks the orders, then the lines, each in id order.
3. **No over-receipt, no tolerance.** A quantity above the open quantity (ordered minus received) is refused with SS403, in the API's words. No tolerance was decided; a supplier who delivers more sends the surplus back or the buyer raises a new order.
4. **Open quantity and status.** Posting raises `received_qty`; the order becomes `partially_received`, or `received` once every line is complete. Every status change raises the order revision (ADR 0029 amendment 4, STAGE_7_PLAN 14.14).
5. **A posted receipt is final.** A trigger refuses any update or delete of a receipt or its lines (SS503). A wrong receipt is corrected in Inventory with a stock adjustment using the reason `GOODS_RECEIPT_ERROR` ("Goods receipt error", either direction, a note required). The order's open quantity is **not** restored.
6. **Event.** The handler writes `GoodsReceiptPosted` in the same transaction. It carries each received line (receipt line id, order and order line, part, quantity, unit cost) and, for each order the receipt touched, the order's full state after posting: revision, expected arrival and every line still open, or none once received. Inventory posts `RECEIPT_PO` from the lines and applies each order state like a release, gated by the order revision (7q2). Receipts and releases travel through different queues, so a receipt may overtake its order's release; a full state keeps the expected receipts right whatever the order of arrival, which only the received lines could not.
7. **Exactly one movement per receipt line (7q2).** `inventory.stock_movement` is partitioned by date, so a unique index there would have to include the date. Inventory records each posting in `inventory.goods_receipt_posting`, keyed by the receipt line id, in the transaction of the movement, so a second movement for the same line fails on the primary key, whatever the inbox says.
8. **Transitional until 7q2 (done in 7q2).** In 7q1 the function still writes the `RECEIPT_PO` movement itself, as the removed `receive_purchase_order_line` did, so `main` keeps receiving stock. 7q2 moves the movement to Inventory's consumer, after which no Procurement object writes another schema.

## Consequences

- **Accepted limitation: no reversal document.** A storno document that lowers `received_qty` and reopens the order is out of scope for stage 7 (tracked in #282). After a correction by stock adjustment, the receipt history still shows the wrong quantity and the order stays received for it; the adjustment and its note explain the difference.
- An over-delivery cannot be booked against the order; the surplus is a separate decision.
- The receipt is a Procurement document and Inventory's stock follows by event, so the stock appears within the event-lag window of ADR 0029; the in-transit term (expected receipts) covers the gap.

## Alternatives considered

- **A receipt tolerance (e.g. +5 %).** Rejected for now: no business rule was given, and a silent tolerance would let the open quantity go negative.
- **Correcting by editing the receipt.** Rejected: a posted document that changes after Inventory has booked it would leave the two modules disagreeing.
- **A unique index on the stock movement.** Not possible on the partitioned ledger without the date in the key; the posting table gives the same guarantee.
