-- =============================================================================
-- T02 — Business logic in the database: UC02 engine hours -> service order,
--       reservation expiry, transfer life cycle (UC01/US11), model promotion,
--       import deduplication, exceptional demand, audit trail, GDPR, retention.
-- =============================================================================
\ir _helpers.sql
BEGIN;
SET LOCAL ROLE smartspare_owner;

-- ---------------------------------------------------------------------------
-- UC02: register a machine, log hours, service order with soft-reserved kit
-- ---------------------------------------------------------------------------
SELECT pg_temp.act_as('mantas.petrauskas');
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year)
SELECT 'TESTLX0000001', mm.id, (SELECT min(id) FROM fleet.customer), oc.id, w.id, 2024
FROM fleet.machine_model mm, ref.operating_condition oc, inventory.warehouse w
WHERE mm.model_name = 'Lexion 8700' AND oc.code = 'NORMAL' AND w.code = 'PNV';
CREATE TEMP TABLE t_m AS SELECT id FROM fleet.machine WHERE vin = 'TESTLX0000001';

SELECT pg_temp.ok((SELECT count(*) = 0 FROM fleet.log_engine_hours((SELECT id FROM t_m), 440, now() - interval '10 days')),
                  'UC02: first reading 440 h drafts nothing (60 h to the 500 h service)');
SELECT pg_temp.expect_error(
    (SELECT current_engine_hours = 440 FROM fleet.machine WHERE id = (SELECT id FROM t_m)),$$SELECT * FROM fleet.log_engine_hours((SELECT id FROM t_m), 312, now() - interval '5 days')$$,
                            'SS100', 'UC02 A1: odometer rollback 312 h < 440 h rejected');
SELECT pg_temp.expect_error(
    (SELECT current_engine_hours = 440 FROM fleet.machine WHERE id = (SELECT id FROM t_m)),$$SELECT * FROM fleet.log_engine_hours((SELECT id FROM t_m), 900, now() - interval '9 days')$$,
                            'SS101', 'UC02 step 3: +460 h within one day is physically implausible');
SELECT pg_temp.expect_error(
    (SELECT current_engine_hours = 440 FROM fleet.machine WHERE id = (SELECT id FROM t_m)),$$SELECT * FROM fleet.log_engine_hours((SELECT id FROM t_m), 500, now() - interval '11 days')$$,
                            'SS103', 'Reading older than the last reading rejected');

CREATE TEMP TABLE t_so AS SELECT * FROM fleet.log_engine_hours((SELECT id FROM t_m), 512, now() - interval '1 hour');
SELECT pg_temp.ok((SELECT count(*) = 1 AND bool_and(due_engine_hours = 500) AND NOT bool_or(fully_reserved) FROM t_so),
                  'UC02 steps 4-6: 512 h crosses 500 h -> one drafted service order; its kit is reserved by Inventory');
SELECT pg_temp.ok((SELECT count(*) = 0 FROM inventory.stock_reservation r JOIN fleet.service_order_line l ON l.id = r.service_order_line_id
                   WHERE l.service_order_id = (SELECT service_order_id FROM t_so)),
                  'X6: the draft is module-local, Fleet writes no hold (stage 6)');
-- UC02 step 7, as Inventory's consumer of ServiceOrderDrafted and Fleet's consumer of ServiceKitReserved do it.
CREATE TEMP TABLE t_uc02_kit AS
SELECT * FROM inventory.reserve_service_kit(
    (SELECT warehouse_id FROM fleet.service_order WHERE id = (SELECT service_order_id FROM t_so)),
    (SELECT array_agg(id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = (SELECT service_order_id FROM t_so)),
    (SELECT array_agg(part_id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = (SELECT service_order_id FROM t_so)),
    (SELECT array_agg(qty_required ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = (SELECT service_order_id FROM t_so)),
    now() + interval '7 days');
UPDATE fleet.service_order_line l SET qty_reserved = k.reserved_qty FROM t_uc02_kit k WHERE l.id = k.service_order_line_id;
UPDATE fleet.service_order SET status = 'parts_reserved', kit_reserved_at = now() WHERE id = (SELECT service_order_id FROM t_so);
SELECT pg_temp.ok((SELECT current_engine_hours = 512 FROM fleet.machine WHERE id = (SELECT id FROM t_m)),
                  'Trigger: machine odometer updated from the reading');
SELECT pg_temp.ok((SELECT count(*) = 5 AND bool_and(r.status = 'soft') AND bool_and(r.expires_at > now() + interval '6 days')
                   FROM inventory.stock_reservation r JOIN fleet.service_order_line l ON l.id = r.service_order_line_id
                   WHERE l.service_order_id = (SELECT service_order_id FROM t_so)),
                  'UC02: 5 kit parts soft-reserved for 7 days (oil filter, fuel filter, hydraulic filter, belt, oil)');
SELECT pg_temp.ok((SELECT count(*) = 0 FROM fleet.log_engine_hours((SELECT id FROM t_m), 512.5, now() - interval '20 minutes')),
                  'Idempotency: another reading does not draft the 500 h service twice');
SELECT pg_temp.ok((SELECT bool_and(l.qty_reserved = l.qty_required) FROM fleet.service_order_line l
                   WHERE l.service_order_id = (SELECT service_order_id FROM t_so)),
                  'Fleet copy: qty_reserved of every UC02 kit line equals the soft hold (stage 6)');

-- Reservation expiry job
CREATE TEMP TABLE t_before AS
SELECT b.warehouse_id, b.part_id, b.reserved_qty FROM inventory.stock_balance b
JOIN inventory.stock_reservation r ON r.warehouse_id = b.warehouse_id AND r.part_id = b.part_id
JOIN fleet.service_order_line l ON l.id = r.service_order_line_id
WHERE l.service_order_id = (SELECT service_order_id FROM t_so);
-- The job passes its clock (TimeProvider); eight days later the 7-day holds are overdue. Fleet reopens the order on
-- ServiceKitReservationExpired (C# tests, stage 6).
CREATE TEMP TABLE t_expired AS SELECT * FROM inventory.expire_soft_reservations(now() + interval '8 days');
SELECT pg_temp.ok((SELECT count(*) = 5 FROM t_expired e JOIN fleet.service_order_line l ON l.id = e.service_order_line_id
                   WHERE l.service_order_id = (SELECT service_order_id FROM t_so)),
                  'Expiry job: the 5 kit holds expire at the job clock and their lines are returned for the event');
SELECT pg_temp.ok((SELECT bool_and(b.reserved_qty < t.reserved_qty) FROM t_before t
                   JOIN inventory.stock_balance b USING (warehouse_id, part_id)),
                  'Expiry job: reserved_qty released by trigger');

-- ---------------------------------------------------------------------------
-- UC01 / US11: transfer life cycle and stock effects
-- ---------------------------------------------------------------------------
SELECT pg_temp.act_as('tomas.radzevicius');
CREATE TEMP TABLE t_p AS
SELECT b.part_id, b.on_hand_qty AS klp_on_hand,
       (SELECT on_hand_qty FROM inventory.stock_balance WHERE warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'PNV') AND part_id = b.part_id) AS pnv_on_hand
FROM inventory.stock_balance b JOIN catalog.part p ON p.id = b.part_id
WHERE b.warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP') AND p.oem_part_number = 'CP-4821';

INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by)
SELECT f.id, t.id, util.current_app_user() FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'PNV';
CREATE TEMP TABLE t_tr AS SELECT max(id) AS id FROM inventory.transfer_order;
INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity) SELECT (SELECT id FROM t_tr), part_id, 3 FROM t_p;

SELECT pg_temp.expect_error(
    (SELECT status = 'proposed' FROM inventory.transfer_order WHERE id = (SELECT id FROM t_tr)),$$SELECT inventory.dispatch_transfer((SELECT id FROM t_tr))$$, 'SS301',
                            'RBAC in DB: a brand manager cannot dispatch');
SELECT inventory.approve_transfer((SELECT id FROM t_tr));
SELECT pg_temp.ok((SELECT reserved_qty = 3 FROM inventory.stock_balance WHERE warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP')
                   AND part_id = (SELECT part_id FROM t_p)), 'Approve: firm reservation of 3 at the donor');

SELECT pg_temp.act_as('lukas.vaitkus');   -- keeper of PNV, not of the donor KLP
SELECT pg_temp.expect_error(
    (SELECT status = 'approved' FROM inventory.transfer_order WHERE id = (SELECT id FROM t_tr)),$$SELECT inventory.dispatch_transfer((SELECT id FROM t_tr))$$, 'SS302',
                            'Only a keeper of the donor hub can dispatch');
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT inventory.dispatch_transfer((SELECT id FROM t_tr));
SELECT pg_temp.ok((SELECT on_hand_qty = (SELECT klp_on_hand - 3 FROM t_p) AND reserved_qty = 0
                   FROM inventory.stock_balance WHERE warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP')
                   AND part_id = (SELECT part_id FROM t_p)), 'Dispatch: donor on-hand -3, reservation consumed');
SELECT pg_temp.ok((SELECT in_transit_qty = 3 FROM inventory.v_stock_overview WHERE warehouse_code = 'PNV' AND oem_part_number = 'CP-4821'),
                  'Dispatch: 3 units visible as in transit to Panevėžys (US04)');
SELECT pg_temp.act_as('lukas.vaitkus');
SELECT inventory.receive_transfer((SELECT id FROM t_tr));
SELECT pg_temp.ok((SELECT on_hand_qty = (SELECT pnv_on_hand + 3 FROM t_p) FROM inventory.stock_balance
                   WHERE warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'PNV') AND part_id = (SELECT part_id FROM t_p)),
                  'Receive: recipient on-hand +3');
SELECT pg_temp.ok((SELECT sum(failed_rows) = 0 FROM mart.v_data_quality), 'Reconciliation: ledger = balances after the transfer');

-- Donor safety buffer (US10)
SELECT pg_temp.act_as('tomas.radzevicius');
INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by)
SELECT f.id, t.id, util.current_app_user() FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'UTN';
INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity)
SELECT (SELECT max(id) FROM inventory.transfer_order), part_id,
       (SELECT available_qty FROM inventory.stock_balance WHERE warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP') AND part_id = t_p.part_id)
FROM t_p;
SELECT pg_temp.expect_error(
    (SELECT t.status = 'proposed' AND f.code = 'KLP' AND EXISTS (SELECT 1 FROM inventory.transfer_order_line WHERE transfer_order_id = t.id) FROM inventory.transfer_order t JOIN inventory.warehouse f ON f.id = t.from_warehouse_id WHERE t.id = (SELECT max(id) FROM inventory.transfer_order)),$$SELECT inventory.approve_transfer((SELECT max(id) FROM inventory.transfer_order))$$, 'SS201',
                            'US10: donor may not give away its safety stock');

-- ---------------------------------------------------------------------------
-- Service kits (stage 6, #12): inventory.reserve_service_kit, the stock invariant, Fleet's qty_reserved copy
-- ---------------------------------------------------------------------------
SELECT pg_temp.act_as('tomas.radzevicius');
CREATE TEMP TABLE t_kit AS
SELECT b.warehouse_id, b.part_id, b.available_qty AS avail, b.on_hand_qty AS on_hand
FROM inventory.stock_balance b JOIN catalog.part p ON p.id = b.part_id
WHERE b.warehouse_id = (SELECT id FROM inventory.warehouse WHERE code = 'KLP') AND p.oem_part_number = 'CP-4821';
SELECT pg_temp.ok((SELECT avail >= 1 FROM t_kit), 'Kit test: the part has available stock at KLP');

CREATE TEMP TABLE t_res AS
SELECT * FROM inventory.reserve_service_kit((SELECT warehouse_id FROM t_kit), ARRAY[9100000001::bigint],
                                            ARRAY[(SELECT part_id FROM t_kit)], ARRAY[(SELECT avail + 5 FROM t_kit)],
                                            now() + interval '7 days');
SELECT pg_temp.ok((SELECT reserved_qty = (SELECT avail FROM t_kit) FROM t_res),
                  'Partial reservation: a short kit line holds what is available, not more');
SELECT pg_temp.ok((SELECT available_qty = 0 AND reserved_qty <= on_hand_qty FROM inventory.stock_balance
                   WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM t_kit)),
                  'Invariant: available = on_hand - reserved reaches 0, reserved stays <= on_hand');
CREATE TEMP TABLE t_res2 AS
SELECT * FROM inventory.reserve_service_kit((SELECT warehouse_id FROM t_kit), ARRAY[9100000001::bigint],
                                            ARRAY[(SELECT part_id FROM t_kit)], ARRAY[(SELECT avail + 5 FROM t_kit)],
                                            now() + interval '7 days');
SELECT pg_temp.ok((SELECT reserved_qty = (SELECT avail FROM t_kit) FROM t_res2)
                  AND (SELECT count(*) = 1 FROM inventory.stock_reservation WHERE service_order_line_id = 9100000001),
                  'Idempotent per line: reserving the same line again adds no second hold');
SELECT pg_temp.ok((SELECT reserved_qty = 0 FROM inventory.reserve_service_kit((SELECT warehouse_id FROM t_kit), ARRAY[9100000002::bigint],
                                            ARRAY[(SELECT part_id FROM t_kit)], ARRAY[1::numeric], now() + interval '7 days')),
                  'Nothing available: the line is reported with 0 reserved');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1) AND EXISTS (SELECT 1 FROM catalog.part WHERE id = 1),$$SELECT * FROM inventory.reserve_service_kit(1::smallint, ARRAY[9100000003::bigint], ARRAY[1::bigint],
                                                                         ARRAY[1::numeric], now() - interval '1 minute')$$,
                            '22023', 'A soft hold needs an expiry in the future');

-- Transfers use available = on_hand - reserved: on hand is there, but the kit holds it.
INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by, is_urgent)
SELECT f.id, t.id, util.current_app_user(), true FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'PNV';
INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity)
SELECT (SELECT max(id) FROM inventory.transfer_order), part_id, 1 FROM t_kit;
SELECT pg_temp.ok((SELECT on_hand_qty >= 1 FROM inventory.stock_balance WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM t_kit)),
                  'Kit test: one unit is still on hand');
SELECT pg_temp.expect_error(
    (SELECT t.status = 'proposed' AND EXISTS (SELECT 1 FROM inventory.transfer_order_line WHERE transfer_order_id = t.id) FROM inventory.transfer_order t WHERE t.id = (SELECT max(id) FROM inventory.transfer_order)),$$SELECT inventory.approve_transfer((SELECT max(id) FROM inventory.transfer_order))$$, 'SS200',
                            'Transfers use available stock: a unit held for a service kit cannot be transferred');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_balance WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM t_kit)),$$UPDATE inventory.stock_balance SET reserved_qty = -1
                              WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM t_kit)$$,
                            '23514', 'NFR03: reserved quantity is never negative');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.service_order_line),$$UPDATE fleet.service_order_line SET qty_reserved = qty_required + 1
                              WHERE id = (SELECT min(id) FROM fleet.service_order_line)$$,
                            '23514', 'Fleet copy: qty_reserved never exceeds qty_required');

-- ---------------------------------------------------------------------------
-- Procurement rules
-- ---------------------------------------------------------------------------
SELECT pg_temp.act_as('rasa.kazlauskiene');
INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
SELECT s.id, w.id, util.current_app_user() FROM procurement.supplier s, inventory.warehouse w WHERE s.code = 'JD-PD' AND w.code = 'VLN';
CREATE TEMP TABLE t_po AS SELECT max(id) AS id FROM procurement.purchase_order;
SELECT pg_temp.expect_error(
    (SELECT status = 'draft' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'RE900004'),
    $$INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
      SELECT (SELECT id FROM t_po), id, 7 FROM catalog.part WHERE oem_part_number = 'RE900004'$$,
    'SS400', 'US12: 7 L of oil violates MOQ 20 / pack 20');
SELECT pg_temp.expect_error(
    (SELECT status = 'draft' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'),
    $$INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
      SELECT (SELECT id FROM t_po), id, 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'$$,
    'SS401', 'US12: a Claas part cannot be ordered from John Deere');
INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
SELECT (SELECT id FROM t_po), id, 800 FROM catalog.part WHERE oem_part_number = 'RE900004';
SELECT pg_temp.ok((SELECT total_amount = 800 * l.unit_price FROM procurement.purchase_order po
                   JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id WHERE po.id = (SELECT id FROM t_po)),
                  'Trigger: price taken from the valid price list and PO total maintained');
SELECT procurement.submit_purchase_order((SELECT id FROM t_po));
SELECT pg_temp.expect_error(
    (SELECT status = 'pending_approval' AND approval_required AND created_by = util.current_app_user() FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),$$SELECT procurement.approve_purchase_order((SELECT id FROM t_po))$$, 'SS301',
                            'US14: author cannot approve her own PO above EUR 5,000');
SELECT pg_temp.act_as('vida.mockute');
SELECT procurement.approve_purchase_order((SELECT id FROM t_po));
SELECT pg_temp.ok((SELECT status = 'approved' AND expected_arrival_date > current_date FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'US14: sponsor approves; expected arrival = today + supplier lead time');
-- PR 7o2 (STAGE_7_PLAN 14.12 item 5): return to draft clears the approval and the decision of submit; only a released
-- order is exported; resubmission decides the threshold again.
SELECT procurement.return_purchase_order_to_draft((SELECT id FROM t_po), 'T02: supplier offers a better price next week');
SELECT pg_temp.ok((SELECT status = 'draft' AND approval_required IS NULL AND approved_by IS NULL AND released_by IS NULL
                          AND release_kind IS NULL AND expected_arrival_date IS NULL
                   FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'PR 7o2: return to draft clears any approval, the release and the decision of submit');
SELECT pg_temp.act_as('rasa.kazlauskiene');
SELECT pg_temp.expect_error_containing(
    (SELECT status = 'draft' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),$$SELECT procurement.export_purchase_order((SELECT id FROM t_po))$$,
    'SS300', 'A purchase order that is draft cannot be exported; only a released one can.', 'PR 7o2: only a released order is exported');
SELECT pg_temp.expect_error_containing(
    (SELECT status = 'draft' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),$$SELECT procurement.return_purchase_order_to_draft((SELECT id FROM t_po), 'again')$$,
    'SS300', 'A purchase order that is draft cannot be returned to draft.', 'PR 7o2: a draft is not returned to draft');
SELECT procurement.submit_purchase_order((SELECT id FROM t_po));
SELECT pg_temp.ok((SELECT status = 'pending_approval' AND approval_required FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'PR 7o2: resubmission decides the threshold again');
-- PR 7p1 (STAGE_7_PLAN 14.14): every status change raises the order revision, a direct write never sets it; received
-- goods are never undone: no return to draft once anything arrived, and a cancellation closes only what is still open.
CREATE TEMP TABLE t_rev AS SELECT revision FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po);
SELECT pg_temp.act_as('vida.mockute');
SELECT procurement.approve_purchase_order((SELECT id FROM t_po));
SELECT pg_temp.ok((SELECT revision = (SELECT revision + 1 FROM t_rev) FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'PR 7p1: a status change raises the order revision by one');
UPDATE procurement.purchase_order SET revision = 0, is_urgent = is_urgent WHERE id = (SELECT id FROM t_po);
SELECT pg_temp.ok((SELECT revision = (SELECT revision + 1 FROM t_rev) FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'PR 7p1: a write without a status change keeps the revision; a direct write never lowers it');
UPDATE procurement.purchase_order SET revision = 999 WHERE id = (SELECT id FROM t_po);
SELECT pg_temp.ok((SELECT revision = (SELECT revision + 2 FROM t_rev) FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
                  'PR 7q1 (ADR 0031): an explicit raise (as a receipt asks) adds exactly one, never jumps');
UPDATE procurement.purchase_order_line SET received_qty = 100 WHERE purchase_order_id = (SELECT id FROM t_po);
UPDATE procurement.purchase_order SET status = 'partially_received' WHERE id = (SELECT id FROM t_po);
SELECT pg_temp.expect_error_containing(
    (SELECT status = 'partially_received' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po))
      AND EXISTS (SELECT 1 FROM procurement.purchase_order_line WHERE purchase_order_id = (SELECT id FROM t_po) AND received_qty > 0),
    $$SELECT procurement.return_purchase_order_to_draft((SELECT id FROM t_po), 'T02: undo')$$,
    'SS300', 'A purchase order with received goods cannot be returned to draft.', 'PR 7p1: received goods are never undone by a return to draft');
SELECT procurement.cancel_purchase_order((SELECT id FROM t_po), 'T02: the rest is no longer needed');
SELECT pg_temp.ok((SELECT po.status = 'cancelled' AND l.received_qty = 100 AND l.quantity = 800
                   FROM procurement.purchase_order po JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
                   WHERE po.id = (SELECT id FROM t_po)),
                  'PR 7p1: cancelling a partially received order closes the rest; what was received stays received');
SELECT pg_temp.expect_error_containing(
    (SELECT status = 'cancelled' FROM procurement.purchase_order WHERE id = (SELECT id FROM t_po)),
    $$SELECT procurement.cancel_purchase_order((SELECT id FROM t_po), 'again')$$,
    'SS300', 'A purchase order that is cancelled cannot be cancelled.', 'PR 7p1: a cancelled order is not cancelled again');

-- PR 7p2 (STAGE_7_PLAN 14.14 item 5, X13): Inventory's expected receipts follow the order revision, whatever order the
-- events arrive in. Order -990001 at KLP, one line of 7 units; the events arrive as r5 released, r3 returned, r2 released,
-- r6 cancelled, r4 released.
CREATE TEMP TABLE t_er AS
SELECT w.id AS warehouse_id, p.id AS part_id, inventory.fn_in_transit_qty(w.id, p.id) AS in_transit_before
FROM inventory.warehouse w, catalog.part p WHERE w.code = 'KLP' AND p.oem_part_number = 'CP-4821';
-- Each apply runs in its own statement (a check in the same statement would read the snapshot taken before the write).
CREATE TEMP TABLE t_apply (step text PRIMARY KEY, applied boolean);
INSERT INTO t_apply SELECT 'r5', inventory.apply_purchase_order_released(now(), -990001, 'PO-2099-990001', 1, (SELECT warehouse_id FROM t_er), current_date + 7, 5,
    ARRAY[-1]::bigint[], ARRAY[(SELECT part_id FROM t_er)], ARRAY[7]::numeric[]);
SELECT pg_temp.ok((SELECT applied FROM t_apply WHERE step = 'r5') AND (SELECT open_qty = 7 FROM inventory.expected_receipt WHERE purchase_order_line_id = -1),
                  'PR 7p2: a release creates the expected receipts of its open lines');
SELECT pg_temp.ok(inventory.fn_in_transit_qty((SELECT warehouse_id FROM t_er), (SELECT part_id FROM t_er)) = (SELECT in_transit_before + 7 FROM t_er),
                  'X13: the in-transit quantity counts the expected receipt');
SELECT pg_temp.ok(array_to_string(inventory.warehouse_archive_reasons((SELECT warehouse_id FROM t_er)), '; ') LIKE '%open purchase order(s) expected here%',
                  'PR 7p2: open expected receipts are a reason the hub cannot be archived');
INSERT INTO t_apply SELECT 'r3', inventory.apply_purchase_order_closed(now(), -990001, 'PO-2099-990001', 3);
SELECT pg_temp.ok(NOT (SELECT applied FROM t_apply WHERE step = 'r3') AND (SELECT count(*) = 1 FROM inventory.expected_receipt WHERE purchase_order_id = -990001),
                  'PR 7p2 (14.14): an older return to draft (r3) never deletes the receipts of a newer release (r5)');
INSERT INTO t_apply SELECT 'r2', inventory.apply_purchase_order_released(now(), -990001, 'PO-2099-990001', 1, (SELECT warehouse_id FROM t_er), current_date + 1, 2,
    ARRAY[-1]::bigint[], ARRAY[(SELECT part_id FROM t_er)], ARRAY[99]::numeric[]);
SELECT pg_temp.ok(NOT (SELECT applied FROM t_apply WHERE step = 'r2') AND (SELECT open_qty = 7 AND expected_arrival_date = current_date + 7 FROM inventory.expected_receipt WHERE purchase_order_line_id = -1),
                  'PR 7p2 (14.14): an older release (r2) never overwrites a newer one (r5)');
INSERT INTO t_apply SELECT 'r6', inventory.apply_purchase_order_closed(now(), -990001, 'PO-2099-990001', 6);
SELECT pg_temp.ok((SELECT applied FROM t_apply WHERE step = 'r6') AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = -990001)
                  AND (SELECT NOT is_open AND revision = 6 FROM inventory.expected_receipt_order WHERE purchase_order_id = -990001),
                  'PR 7p2: a newer cancellation (r6) removes the receipts and keeps a tombstone with its revision');
INSERT INTO t_apply SELECT 'r4', inventory.apply_purchase_order_released(now(), -990001, 'PO-2099-990001', 1, (SELECT warehouse_id FROM t_er), current_date + 7, 4,
    ARRAY[-1]::bigint[], ARRAY[(SELECT part_id FROM t_er)], ARRAY[7]::numeric[]);
SELECT pg_temp.ok(NOT (SELECT applied FROM t_apply WHERE step = 'r4') AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = -990001),
                  'PR 7p2 (14.14): a release older than the tombstone (r4 after r6) never revives the receipts');
INSERT INTO t_apply SELECT 'b2', inventory.apply_purchase_order_closed(now(), -990002, 'PO-2099-990002', 2);
INSERT INTO t_apply SELECT 'b1', inventory.apply_purchase_order_released(now(), -990002, 'PO-2099-990002', 1, (SELECT warehouse_id FROM t_er), current_date, 1,
    ARRAY[-2]::bigint[], ARRAY[(SELECT part_id FROM t_er)], ARRAY[3]::numeric[]);
SELECT pg_temp.ok((SELECT applied FROM t_apply WHERE step = 'b2') AND NOT (SELECT applied FROM t_apply WHERE step = 'b1') AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = -990002),
                  'PR 7p2 (14.14): a cancellation that arrives before its release keeps the release out');
INSERT INTO inventory.warehouse (code, name, city, is_archived, archived_at) VALUES ('TWOARC', 'T02 archived hub', 'Test', true, now());
INSERT INTO t_apply SELECT 'arc', inventory.apply_purchase_order_released(now(), -990003, 'PO-2099-990003', 1,
    (SELECT id FROM inventory.warehouse WHERE code = 'TWOARC'), current_date, 3, ARRAY[-3]::bigint[], ARRAY[(SELECT part_id FROM t_er)], ARRAY[1]::numeric[]);
SELECT pg_temp.ok(NOT (SELECT applied FROM t_apply WHERE step = 'arc')
                  AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt WHERE purchase_order_id = -990003)
                  AND (SELECT NOT is_open AND refused_reason = 'The warehouse TWOARC is archived and cannot be chosen.'
                       FROM inventory.expected_receipt_order WHERE purchase_order_id = -990003)
                  AND EXISTS (SELECT 1 FROM inventory.v_refused_expected_receipt WHERE purchase_order_id = -990003 AND warehouse_code = 'TWOARC'),
                  'PR 7p2 (14.10 item 3, ADR 0029 amendment 4): a release for an archived hub expects nothing and is parked with the API''s sentence, listed for the alert');
INSERT INTO t_apply SELECT 'arc-cancel', inventory.apply_purchase_order_closed(now(), -990003, 'PO-2099-990003', 4);
SELECT pg_temp.ok((SELECT applied FROM t_apply WHERE step = 'arc-cancel')
                  AND NOT EXISTS (SELECT 1 FROM inventory.v_refused_expected_receipt WHERE purchase_order_id = -990003),
                  'ADR 0029 amendment 4: a newer event of the parked order (here its cancellation) clears the refusal');

-- PR 7q1 (ADR 0031, STAGE_7_PLAN 14.15): a goods receipt reduces the open quantity, raises the revision, never exceeds the
-- open quantity and is final. The demo's partially received order at VLN (JD-PD), received by the administrator.
SELECT pg_temp.act_as('admin.smartspare');
CREATE TEMP TABLE t_gr AS
SELECT po.id AS po_id, po.number, po.supplier_id, po.warehouse_id, po.revision,
       (SELECT min(l.id) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id AND l.received_qty < l.quantity) AS line_id
FROM procurement.purchase_order po JOIN procurement.supplier s ON s.id = po.supplier_id
WHERE s.code = 'JD-PD' AND po.status = 'partially_received' ORDER BY po.id LIMIT 1;
SELECT pg_temp.ok((SELECT line_id IS NOT NULL FROM t_gr), 'PR 7q1: the demo data has a partially received order with an open line');
CREATE TEMP TABLE t_gr_open AS SELECT quantity - received_qty AS open FROM procurement.purchase_order_line WHERE id = (SELECT line_id FROM t_gr);
CREATE TEMP TABLE t_gr_id AS
SELECT procurement.post_goods_receipt(supplier_id, warehouse_id, 'T02-DN', ARRAY[line_id], ARRAY[1]::numeric[]) AS id FROM t_gr;
SELECT pg_temp.ok((SELECT number ~ '^GR-\d{4}-\d{6}$' FROM procurement.goods_receipt WHERE id = (SELECT id FROM t_gr_id))
                  AND (SELECT quantity - received_qty = (SELECT open - 1 FROM t_gr_open) FROM procurement.purchase_order_line WHERE id = (SELECT line_id FROM t_gr))
                  AND (SELECT revision = (SELECT revision + 1 FROM t_gr) AND status = 'partially_received' FROM procurement.purchase_order WHERE id = (SELECT po_id FROM t_gr)),
                  'PR 7q1: a receipt reduces the open quantity and raises the revision, also when the order stays partially received');
SELECT pg_temp.expect_error_containing(
    (SELECT quantity - received_qty = (SELECT open - 1 FROM t_gr_open) FROM procurement.purchase_order_line WHERE id = (SELECT line_id FROM t_gr)),
    $$SELECT procurement.post_goods_receipt(supplier_id, warehouse_id, NULL, ARRAY[line_id], ARRAY[(SELECT open FROM t_gr_open)]) FROM t_gr$$,
    'SS403', 'an over-receipt is refused', 'PR 7q1 (ADR 0031): an over-receipt is refused in the database, no tolerance');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.goods_receipt_line WHERE goods_receipt_id = (SELECT id FROM t_gr_id)),
    $$UPDATE procurement.goods_receipt_line SET quantity = 2 WHERE goods_receipt_id = (SELECT id FROM t_gr_id)$$,
    'SS503', 'PR 7q1 (ADR 0031): a posted goods receipt is final, for the owner too');
SELECT pg_temp.ok(EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'GOODS_RECEIPT_ERROR' AND direction = 'BOTH' AND requires_note AND NOT is_archived),
                  'PR 7q1 (ADR 0031): a wrong receipt is corrected by an adjustment with the reason GOODS_RECEIPT_ERROR, seeded everywhere');
-- PR 7q2 (ADR 0031 decision 7): Inventory posts the receipt from GoodsReceiptPosted, one RECEIPT_PO per receipt line,
-- guaranteed by the key of inventory.goods_receipt_posting; a redelivery under another message id moves nothing.
CREATE TEMP TABLE t_gr_stock AS
SELECT coalesce((SELECT b.on_hand_qty FROM inventory.stock_balance b JOIN procurement.goods_receipt_line l ON l.part_id = b.part_id
                 WHERE l.goods_receipt_id = (SELECT id FROM t_gr_id) AND b.warehouse_id = (SELECT warehouse_id FROM t_gr)), 0) AS before;
CREATE TEMP TABLE t_gr_post (round int, moved int);
INSERT INTO t_gr_post
SELECT 1, inventory.post_goods_receipt(gr.received_at, gr.id, gr.number, gr.warehouse_id, array_agg(l.id), array_agg(l.purchase_order_line_id),
                                       array_agg(l.part_id), array_agg(l.quantity), array_agg(l.unit_cost))
FROM procurement.goods_receipt gr JOIN procurement.goods_receipt_line l ON l.goods_receipt_id = gr.id WHERE gr.id = (SELECT id FROM t_gr_id) GROUP BY gr.id;
INSERT INTO t_gr_post
SELECT 2, inventory.post_goods_receipt(gr.received_at, gr.id, gr.number, gr.warehouse_id, array_agg(l.id), array_agg(l.purchase_order_line_id),
                                       array_agg(l.part_id), array_agg(l.quantity), array_agg(l.unit_cost))
FROM procurement.goods_receipt gr JOIN procurement.goods_receipt_line l ON l.goods_receipt_id = gr.id WHERE gr.id = (SELECT id FROM t_gr_id) GROUP BY gr.id;
SELECT pg_temp.ok((SELECT moved = 1 FROM t_gr_post WHERE round = 1) AND (SELECT moved = 0 FROM t_gr_post WHERE round = 2)
                  AND (SELECT count(*) = 1 FROM inventory.stock_movement m JOIN procurement.goods_receipt gr ON gr.number = m.external_doc_ref
                       WHERE gr.id = (SELECT id FROM t_gr_id) AND m.movement_type_code = 'RECEIPT_PO')
                  AND (SELECT b.on_hand_qty = (SELECT before + 1 FROM t_gr_stock) FROM inventory.stock_balance b
                       JOIN procurement.goods_receipt_line l ON l.part_id = b.part_id
                       WHERE l.goods_receipt_id = (SELECT id FROM t_gr_id) AND b.warehouse_id = (SELECT warehouse_id FROM t_gr)),
                  'PR 7q2 (ADR 0031): a receipt line gives exactly one RECEIPT_PO; posting it again moves nothing');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.goods_receipt_posting WHERE goods_receipt_id = (SELECT id FROM t_gr_id)),
    $$INSERT INTO inventory.goods_receipt_posting (goods_receipt_line_id, goods_receipt_id, receipt_number, purchase_order_line_id, warehouse_id,
                                                  part_id, quantity, unit_cost, movement_occurred_at)
      SELECT goods_receipt_line_id, goods_receipt_id, receipt_number, purchase_order_line_id, warehouse_id, part_id, quantity, unit_cost, now()
      FROM inventory.goods_receipt_posting WHERE goods_receipt_id = (SELECT id FROM t_gr_id)$$,
    '23505', 'PR 7q2 (ADR 0031 decision 7): the database key refuses a second posting of the same receipt line, not only the inbox');

-- ---------------------------------------------------------------------------
-- Model registry (KPI-02)
-- ---------------------------------------------------------------------------
SELECT pg_temp.ok((SELECT count(*) = 1 FROM forecast.ml_model_version WHERE status = 'active'), 'Exactly one active model');
SELECT pg_temp.ok((SELECT status = 'rejected' FROM forecast.ml_model_version WHERE version_label = 'v1.1'),
                  'KPI-02: candidate only 4 % better than SES was rejected automatically');
SET LOCAL ROLE smartspare_jobs;
SELECT pg_temp.expect_error(EXISTS (SELECT 1 FROM forecast.ml_model_version WHERE status = 'active'),
    $$UPDATE forecast.ml_model_version SET status = 'retired' WHERE status = 'active'$$, '42501', 'Jobs cannot activate/retire models directly — only forecast.promote_model()');
SET LOCAL ROLE smartspare_owner;

-- ---------------------------------------------------------------------------
-- Import pipeline: duplicate file, exceptional demand excluded from the mart
-- ---------------------------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM raw.import_batch),
    $$INSERT INTO raw.import_batch (source, file_name, file_sha256) SELECT source, 'renamed.csv', file_sha256 FROM raw.import_batch LIMIT 1$$,
    '23505', 'Deduplication: the same file content (SHA-256) cannot be imported twice');
SELECT pg_temp.ok((SELECT error_rows = 10 AND loaded_rows = 40 AND status = 'loaded' FROM raw.import_batch WHERE file_name = 'erp_demand_corrections.csv'),
                  'Data quality: 10 invalid rows reported, 150 duplicates skipped, 40 new rows loaded');
SELECT pg_temp.ok((SELECT status = 'failed' AND loaded_rows = 0 FROM raw.import_batch WHERE file_name = 'catalogue_price_update_bad.csv'),
                  'Quality gate: batch with 7.9 % errors rejected as a whole');
SELECT pg_temp.ok((SELECT count(DISTINCT error_code) >= 4 FROM staging.import_error), 'Validation error codes recorded per row and column');
SELECT pg_temp.ok(
    (SELECT coalesce(sum(d.demand_qty), 0) FROM mart.mv_weekly_demand d) =
    (SELECT sum(m.quantity) FROM inventory.stock_movement m JOIN ref.movement_type t ON t.code = m.movement_type_code AND t.is_demand
     WHERE NOT EXISTS (SELECT 1 FROM inventory.demand_exception e WHERE e.movement_id = m.id AND e.movement_occurred_at = m.occurred_at)
       AND m.occurred_at < (SELECT max(finished_at) FROM mart.refresh_log)),
    'US08: weekly demand mart = all demand except flagged exceptional lines');

-- ---------------------------------------------------------------------------
-- Audit trail (US18), GDPR anonymisation, retention
-- ---------------------------------------------------------------------------
SELECT pg_temp.act_as('rasa.kazlauskiene');
SELECT set_config('app.reason', 'Supplier price increase 2026', true);
UPDATE catalog.part SET unit_cost = unit_cost + 1 WHERE oem_part_number = 'RE900001';
SELECT pg_temp.ok((SELECT changed_columns = ARRAY['unit_cost'] AND reason = 'Supplier price increase 2026'
                          AND user_id = util.current_app_user() AND old_values ? 'unit_cost'
                   FROM audit.audit_log WHERE table_name = 'catalog.part' ORDER BY id DESC LIMIT 1),
                  'US18: audit row with user, previous/new value and reason');
-- #71: an UPDATE row names the changed record, also for a composite key (*_id columns joined in name order).
SELECT pg_temp.ok((SELECT record_id = (SELECT id::text FROM catalog.part WHERE oem_part_number = 'RE900001')
                   FROM audit.audit_log WHERE table_name = 'catalog.part' AND action = 'UPDATE' ORDER BY id DESC LIMIT 1),
                  'Audit: an UPDATE row carries the id of the changed record (#71)');
UPDATE inventory.warehouse_part SET safety_stock_qty = safety_stock_qty + 1
WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM inventory.warehouse_part ORDER BY warehouse_id, part_id LIMIT 1);
SELECT pg_temp.ok((SELECT a.record_id = (SELECT part_id || '|' || warehouse_id FROM inventory.warehouse_part
                                          ORDER BY warehouse_id, part_id LIMIT 1)
                   FROM audit.audit_log a WHERE a.table_name = 'inventory.warehouse_part' AND a.action = 'UPDATE'
                   ORDER BY a.id DESC LIMIT 1),
                  'Audit: an UPDATE row of a composite key carries its key columns (#71)');
SELECT pg_temp.act_as('admin.smartspare');
UPDATE iam.employee SET full_name = 'Rasa Kazlauskienė-Test', email = 'rasa.test@dealer.example' WHERE code = 'E0002';
SELECT pg_temp.ok((SELECT NOT (coalesce(new_values, '{}') ? 'email') AND NOT (coalesce(new_values, '{}') ? 'full_name')
                   FROM audit.audit_log WHERE table_name = 'iam.employee' ORDER BY id DESC LIMIT 1) IS NOT FALSE,
                  'GDPR: personal data columns are never copied into the audit trail');
SELECT pg_temp.ok((SELECT count(*) FROM audit.audit_log WHERE table_name IN ('iam.app_user', 'iam.employee') AND (new_values ? 'email' OR old_values ? 'email')) = 0,
                  'GDPR: no e-mail address anywhere in the audit trail');
SELECT pg_temp.ok((SELECT u.password_hash IS NULL AND NOT u.is_active AND u.anonymised_at IS NOT NULL
                          AND e.full_name = 'Anonymised Employee' AND e.email IS NULL AND e.phone IS NULL AND e.is_archived
                   FROM iam.app_user u JOIN iam.employee e ON e.id = u.employee_id WHERE u.id = '00000000-0000-4000-8000-000000000012'),
                  'GDPR Art. 17: former employee and account anonymised, rows kept');
SELECT pg_temp.ok((SELECT count(*) > 0 FROM audit.audit_log WHERE user_id IS NOT NULL), 'Audit references stay valid after anonymisation');

CREATE TEMP TABLE t_parts AS SELECT count(*) AS n FROM pg_inherits WHERE inhparent = 'audit.audit_log'::regclass;
CALL audit.purge_expired(interval '180 days');
SELECT pg_temp.ok((SELECT count(*) FROM pg_inherits WHERE inhparent = 'audit.audit_log'::regclass) < (SELECT n FROM t_parts),
                  'Retention: audit partitions older than 180 days dropped');
SELECT pg_temp.ok((SELECT min(occurred_at) >= date_trunc('month', now() - interval '180 days') - interval '1 month' FROM audit.audit_log),
                  'Retention: no audit record older than the retention window');


-- ADR 0029 (PR 7j1b): a reading is never lost. At a home hub archived in Fleet's warehouse copy, fleet.log_engine_hours
-- stores the reading and drafts nothing, instead of the guard trigger refusing the whole reading.
SET LOCAL ROLE smartspare_owner;
SELECT pg_temp.act_as('mantas.petrauskas');
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year)
SELECT 'TESTLX0000002', mm.id, (SELECT min(id) FROM fleet.customer), oc.id, w.id, 2024
FROM fleet.machine_model mm, ref.operating_condition oc, inventory.warehouse w
WHERE mm.model_name = 'Lexion 8700' AND oc.code = 'NORMAL' AND w.code = 'MRJ';
SELECT count(*) FROM fleet.log_engine_hours((SELECT id FROM fleet.machine WHERE vin = 'TESTLX0000002'), 440, now() - interval '10 days');
INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
SELECT id, code, name, is_central_hub, true, now() FROM inventory.warehouse WHERE code = 'MRJ'
ON CONFLICT (warehouse_id) DO UPDATE SET is_archived = true;
SELECT pg_temp.ok((SELECT count(*) = 0 FROM fleet.log_engine_hours((SELECT id FROM fleet.machine WHERE vin = 'TESTLX0000002'), 512, now() - interval '1 hour')),
                  'ADR 0029: 512 h at an archived home hub drafts no service order');
SELECT pg_temp.ok((SELECT current_engine_hours = 512 FROM fleet.machine WHERE vin = 'TESTLX0000002')
                  AND NOT EXISTS (SELECT 1 FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id WHERE m.vin = 'TESTLX0000002'),
                  'ADR 0029: the reading is stored all the same (only SS100-SS104 reject a reading)');

-- ---------------------------------------------------------------------------
-- PR 8c1 (ADR 0034 decision 1 and its amendment, STAGE_8_PLAN 14.2): the weekly demand Forecasting copies. A week of
-- 2020 at VLN, empty in the demo data: a planned order issues 2 kit filters and 1 belt added during the service, a repair
-- order issues 1 filter, the counter sells 4 filters and 25 belts, and the 25 belts are flagged exceptional (US08).
-- ---------------------------------------------------------------------------
SET LOCAL ROLE smartspare_owner;
SELECT pg_temp.act_as('mantas.petrauskas');
CREATE TEMP TABLE t_dw AS
SELECT (SELECT id FROM inventory.warehouse WHERE code = 'VLN') AS wh, DATE '2020-01-06' AS wk,
       (('2020-01-07 10:00')::timestamp AT TIME ZONE 'Europe/Vilnius') AS at,
       (SELECT array_agg(part_id ORDER BY part_id) FROM (
            SELECT b.part_id FROM inventory.stock_balance b JOIN inventory.warehouse w ON w.id = b.warehouse_id
            WHERE w.code = 'VLN' AND b.available_qty >= 30 ORDER BY b.part_id LIMIT 2) x) AS parts;
SELECT inventory.record_planned_kit(ARRAY[-880001, -880002, -880003]::bigint[], ARRAY[2, 0, 0]::numeric[]);
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, service_order_line_id, external_doc_ref)
SELECT d.at, d.wh, d.parts[x.p], x.code, x.qty, 10, x.line, x.doc
FROM t_dw d, (VALUES (1, 'ISSUE_SERVICE', 2, -880001, NULL), (2, 'ISSUE_SERVICE', 1, -880002, NULL), (1, 'ISSUE_SERVICE', 1, -880003, NULL),
                     (1, 'ISSUE_SALE', 4, NULL, 'POS-T8C1-1'), (2, 'ISSUE_SALE', 25, NULL, 'POS-T8C1-2'))
             AS x (p, code, qty, line, doc)
ORDER BY x.p, x.code, x.line;
SELECT pg_temp.ok((SELECT dirty_since IS NOT NULL FROM inventory.demand_week_publication p, t_dw d
                   WHERE p.warehouse_id = d.wh AND p.week_start = d.wk),
                  'ADR 0034: a new demand movement marks its hub x week dirty for inventory.demand-publish');
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT pg_temp.ok(pg_temp.holds('Inventory.Demand.Flag'), 'Fixture: the planner may flag exceptional demand');
SELECT inventory.flag_exceptional_demand(m.id, m.occurred_at, 'One-off export order')
FROM inventory.stock_movement m, t_dw d WHERE m.external_doc_ref = 'POS-T8C1-2' AND m.occurred_at = d.at;
CREATE TEMP TABLE t_dw_lines AS SELECT l.* FROM t_dw d, inventory.demand_week_lines(d.wh, d.wk) l;
SELECT pg_temp.ok((SELECT sale_qty = 4 AND repair_qty = 1 AND planned_kit_qty = 2 FROM t_dw_lines, t_dw d WHERE part_id = d.parts[1]),
                  'ADR 0034 amendment: planned kit filters are left out of the statistical series, the repair order''s filter stays');
SELECT pg_temp.ok((SELECT sale_qty = 0 AND repair_qty = 1 AND planned_kit_qty = 0 FROM t_dw_lines, t_dw d WHERE part_id = d.parts[2]),
                  'ADR 0034 amendment and US08: a belt added beyond the kit is repair demand; the flagged export order is left out');
SELECT pg_temp.act_as('admin.smartspare');
CREATE TEMP TABLE t_dw_claim AS SELECT c.* FROM inventory.claim_demand_weeks(1000000) c, t_dw d WHERE c.warehouse_id = d.wh AND c.week_start = d.wk;
SELECT pg_temp.ok((SELECT count(*) = 1 AND bool_and(c.revision = 1) FROM t_dw_claim c)
                  AND (SELECT dirty_since IS NULL FROM inventory.demand_week_publication p, t_dw d WHERE p.warehouse_id = d.wh AND p.week_start = d.wk),
                  'ADR 0034: claiming a dirty week gives it its next revision and clears the mark');
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT inventory.flag_exceptional_demand(m.id, m.occurred_at, 'Duplicate POS entry')
FROM inventory.stock_movement m, t_dw d WHERE m.external_doc_ref = 'POS-T8C1-1' AND m.occurred_at = d.at;
SELECT pg_temp.ok((SELECT dirty_since IS NOT NULL AND revision = 1 FROM inventory.demand_week_publication p, t_dw d
                   WHERE p.warehouse_id = d.wh AND p.week_start = d.wk),
                  'US08: flagging demand of a published week marks it dirty again, so the copy follows');

-- PR 8c2a (ADR 0034 decision 1): an analogue write marks the demand keys dirty; the claim gives the next revision; the
-- published set is the non-trivial rows of catalog.v_part_demand_key (the demo's supersession among them).
SELECT pg_temp.act_as('admin.smartspare');
CREATE TEMP TABLE t_dk1 AS SELECT inventory.claim_demand_keys() AS rev;
CREATE TEMP TABLE t_dk2 AS SELECT inventory.claim_demand_keys() AS rev;
SELECT pg_temp.ok(pg_temp.has_rows('catalog.part_analogue')
                  AND (SELECT rev > 0 FROM t_dk1) AND (SELECT rev IS NULL FROM t_dk2)
                  AND (SELECT dirty_since IS NULL FROM inventory.demand_key_publication WHERE id = 1),
                  'ADR 0034: the demo''s links leave the demand keys dirty; a claim gives the next revision, a second one finds nothing');
UPDATE catalog.part_analogue SET scaling_factor = scaling_factor WHERE id = (SELECT min(id) FROM catalog.part_analogue);
SELECT pg_temp.ok((SELECT dirty_since IS NOT NULL FROM inventory.demand_key_publication WHERE id = 1),
                  'ADR 0034: an analogue write marks the demand keys dirty for inventory.demand-publish');
SELECT pg_temp.ok(EXISTS (SELECT 1 FROM inventory.demand_keys() k WHERE k.current_part_id <> k.part_id)
                  AND (SELECT count(*) FROM inventory.demand_keys())
                      = (SELECT count(*) FROM catalog.v_part_demand_key k WHERE k.current_part_id <> k.part_id OR k.group_id <> k.part_id OR k.factor <> 1),
                  'ADR 0027 decision 5: the published set is every non-trivial demand key, the demo''s supersession among them');

-- PR 8c2b (ADR 0034 decision 1): a route write marks its origin warehouse for inventory.demand-publish; a claim takes it.
CREATE TEMP TABLE t_rt AS
SELECT r.from_warehouse_id, r.to_warehouse_id FROM inventory.warehouse_route r WHERE NOT r.is_archived ORDER BY 1, 2 LIMIT 1;
UPDATE inventory.warehouse_route r SET transit_hours = r.transit_hours FROM t_rt t
 WHERE r.from_warehouse_id = t.from_warehouse_id AND r.to_warehouse_id = t.to_warehouse_id;
SELECT pg_temp.ok(pg_temp.has_rows('t_rt')
                  AND (SELECT p.dirty_since IS NOT NULL FROM inventory.route_publication p, t_rt t WHERE p.warehouse_id = t.from_warehouse_id),
                  'ADR 0034: a route write marks its origin warehouse, so its routes reach Forecasting with the warehouse');
CREATE TEMP TABLE t_rt_claim AS SELECT c.warehouse_id FROM inventory.claim_route_warehouses() c;
SELECT pg_temp.ok((SELECT bool_or(c.warehouse_id = t.from_warehouse_id) FROM t_rt_claim c, t_rt t)
                  AND NOT EXISTS (SELECT 1 FROM inventory.route_publication WHERE dirty_since IS NOT NULL),
                  'ADR 0034: the claim takes every marked warehouse and clears the marks');

-- PR 8d (#104, US08): the planner removes the flag of the 8c1 export order with a reason; the week becomes dirty again.
SELECT pg_temp.act_as('ignas.zukauskas');
CREATE TEMP TABLE t_unflag AS
SELECT e.movement_id, e.movement_occurred_at FROM inventory.demand_exception e
JOIN inventory.stock_movement m ON m.id = e.movement_id AND m.occurred_at = e.movement_occurred_at
WHERE m.external_doc_ref = 'POS-T8C1-2';
UPDATE inventory.demand_week_publication p SET dirty_since = NULL FROM t_dw d WHERE p.warehouse_id = d.wh AND p.week_start = d.wk;
SELECT inventory.unflag_exceptional_demand(u.movement_id, u.movement_occurred_at, 'Turned out to be a regular order') FROM t_unflag u;
SELECT pg_temp.ok(pg_temp.has_rows('t_unflag') AND pg_temp.holds('Inventory.Demand.Flag')
                  AND NOT EXISTS (SELECT 1 FROM inventory.demand_exception e JOIN t_unflag u ON u.movement_id = e.movement_id)
                  AND (SELECT dirty_since IS NOT NULL FROM inventory.demand_week_publication p, t_dw d WHERE p.warehouse_id = d.wh AND p.week_start = d.wk),
                  'US08: unflagging removes the flag and marks the week dirty, so the line returns to the forecasting series');
SELECT pg_temp.expect_error(
    pg_temp.holds('Inventory.Demand.Flag') AND pg_temp.has_rows('t_unflag'),
    $$SELECT inventory.unflag_exceptional_demand(u.movement_id, u.movement_occurred_at, 'Twice is once too often') FROM t_unflag u$$,
    'P0002', 'US08: a line that is not flagged cannot be unflagged');
SELECT pg_temp.act_as('admin.smartspare');

-- PR 8f1b (STAGE_8_PLAN 4.2, 12.1 F4): promote_model decides on the validation origins and against the BA's five benchmarks.
CREATE TEMP TABLE t_pm AS
WITH v AS (
    INSERT INTO forecast.ml_model_version (algorithm, version_label, demand_class_code, training_from, training_to, holdout_from, holdout_to)
    VALUES ('fasttree', 'v8.1', 'LUMPY', DATE '2024-01-01', DATE '2025-06-30', DATE '2025-07-01', DATE '2025-09-30'),
           ('fasttree', 'v8.2', 'LUMPY', DATE '2024-01-01', DATE '2025-06-30', DATE '2025-07-01', DATE '2025-09-30')
    RETURNING id, version_label)
SELECT id, version_label FROM v;
UPDATE forecast.ml_model_version SET status = 'candidate', rmsse = 1, trained_at = now(), artifact_uri = 'db:test'
 WHERE id IN (SELECT id FROM t_pm);
INSERT INTO forecast.benchmark_result (model_version_id, method, demand_class_code, series_count, rmsse, mase, origin_set)
SELECT t.id, x.method::forecast.forecast_method, 'LUMPY', 10, x.rmsse, 1, x.origin_set
FROM t_pm t
JOIN (VALUES ('v8.1', 'fasttree', 1.00, 'validation'), ('v8.1', 'zero', 0.90, 'validation'),
             ('v8.1', 'fasttree', 0.10, 'test'), ('v8.1', 'zero', 0.90, 'test'),
             ('v8.2', 'fasttree', 0.50, 'validation'), ('v8.2', 'zero', 1.00, 'validation'), ('v8.2', 'naive', 0.01, 'validation'))
     AS x (label, method, rmsse, origin_set) ON x.label = t.version_label
ORDER BY 1, 2, 7;
SELECT pg_temp.ok(pg_temp.has_rows('t_pm')
                  AND NOT forecast.promote_model((SELECT id FROM t_pm WHERE version_label = 'v8.1')),
                  'STAGE_8_PLAN 12.1 F4: a model better only on the held-out test origins is not promoted; validation decides');
SELECT pg_temp.ok(forecast.promote_model((SELECT id FROM t_pm WHERE version_label = 'v8.2')),
                  'KPI-02: promotion compares with the BA''s five benchmarks; a better naive forecast does not block it');

-- ADR 0034 amendment 6 (owner, 4 December 2026): the gate judges the served policy on the nested origins 5-6 against the
-- best of the BA's five there; the standalone model's gate is recorded for information only.
CREATE TEMP TABLE t_pp AS
WITH v AS (
    INSERT INTO forecast.ml_model_version (algorithm, version_label, demand_class_code, training_from, training_to, holdout_from, holdout_to)
    VALUES ('fasttree', 'v9.1', 'ERRATIC', DATE '2024-01-01', DATE '2025-06-30', DATE '2025-07-01', DATE '2025-09-30'),
           ('fasttree', 'v9.2', 'ERRATIC', DATE '2024-01-01', DATE '2025-06-30', DATE '2025-07-01', DATE '2025-09-30')
    RETURNING id, version_label)
SELECT id, version_label FROM v;
UPDATE forecast.ml_model_version SET status = 'candidate', rmsse = 1, trained_at = now(), artifact_uri = 'db:test'
 WHERE id IN (SELECT id FROM t_pp);
INSERT INTO forecast.benchmark_result (model_version_id, method, demand_class_code, series_count, rmsse, mase, origin_set)
SELECT t.id, x.method::forecast.forecast_method, 'ERRATIC', 10, x.rmsse, 1, x.origin_set
FROM t_pp t
JOIN (VALUES ('v9.1', 'fasttree', 1.00, 'validation'), ('v9.1', 'zero', 0.90, 'validation'),
             ('v9.1', 'zero', 1.20, 'nested'), ('v9.1', 'ma3', 1.00, 'nested'),
             ('v9.2', 'fasttree', 0.50, 'validation'), ('v9.2', 'zero', 1.00, 'validation'),
             ('v9.2', 'ma3', 1.00, 'nested'), ('v9.2', 'naive', 0.01, 'nested'))
     AS x (label, method, rmsse, origin_set) ON x.label = t.version_label
ORDER BY 1, 2, 7;
INSERT INTO forecast.policy_gate (model_version_id, series_count, policy_rmsse, served_share)
SELECT t.id, 10, CASE t.version_label WHEN 'v9.1' THEN 0.85 ELSE 0.95 END, 0.5 FROM t_pp t ORDER BY 1;
-- The gate runs first, on its own: an AND chain has no evaluation order, so a check beside it could read the old status.
CREATE TEMP TABLE t_pp_result AS SELECT t.version_label, forecast.promote_policy(t.id) AS promoted FROM t_pp t ORDER BY t.id;
SELECT pg_temp.ok(pg_temp.has_rows('t_pp')
                  AND (SELECT promoted FROM t_pp_result WHERE version_label = 'v9.1')
                  AND (SELECT g.passed AND g.benchmark_method = 'ma3' AND g.benchmark_rmsse = 1.00 AND NOT g.model_passed AND v.status = 'active'
                       FROM forecast.policy_gate g JOIN forecast.ml_model_version v ON v.id = g.model_version_id
                       WHERE v.version_label = 'v9.1' AND v.id IN (SELECT id FROM t_pp)),
                  'ADR 0034 amendment 6: a policy 15 % below the best BA benchmark on the nested origins activates the class, though the standalone model fails its own gate');
SELECT pg_temp.ok(NOT (SELECT promoted FROM t_pp_result WHERE version_label = 'v9.2')
                  AND (SELECT NOT g.passed AND g.benchmark_method = 'ma3' AND g.model_passed AND v.status = 'rejected'
                       FROM forecast.policy_gate g JOIN forecast.ml_model_version v ON v.id = g.model_version_id
                       WHERE v.version_label = 'v9.2' AND v.id IN (SELECT id FROM t_pp)),
                  'ADR 0034 amendment 6: a policy only 5 % below the best BA benchmark is rejected, whatever the standalone model or a better naive forecast does');

-- PR 8f1c (ADR 0034 amendment 4): a planner pins a model with a reason; who, when and the reason are recorded.
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT forecast.set_model_pinned((SELECT id FROM t_pm WHERE version_label = 'v8.2'), true, 'Behind the figures of the report');
SELECT pg_temp.ok(pg_temp.holds('Forecasting.Model.Manage')
                  AND (SELECT is_pinned AND pinned_by IS NOT NULL AND pinned_at IS NOT NULL FROM forecast.ml_model_version
                       WHERE id = (SELECT id FROM t_pm WHERE version_label = 'v8.2'))
                  AND EXISTS (SELECT 1 FROM audit.audit_log a WHERE a.table_name LIKE '%ml_model_version' AND a.reason = 'Behind the figures of the report'),
                  'ADR 0034 amendment 4: pinning records who and when, and the audit trail keeps the reason');
SELECT pg_temp.act_as('admin.smartspare');

-- PR 8c1b (ADR 0034 amendment, STAGE_8_PLAN 12.1 and 14.3): the planned-kit share kept on Fleet's lines and its backfill.
SELECT pg_temp.ok(fleet.planned_kit_share(true, 3, 0, 2) = 2 AND fleet.planned_kit_share(true, 1, 0, 2) = 1
                  AND fleet.planned_kit_share(false, 2, 0, 2) = 0 AND fleet.planned_kit_share(true, 2, 0, NULL) = 0
                  AND fleet.planned_kit_share(true, 3, 1, 2) = 1 AND fleet.planned_kit_share(true, 3, 3, 2) = 0,
                  'ADR 0034 amendment: fleet.planned_kit_share follows PlannedKitShare (kit cap, repairs, added parts, issued counted as planned first)');
CREATE TEMP TABLE t_pk AS
SELECT l.id, l.qty_planned, o.maintenance_plan_id IS NOT NULL AS planned,
       fleet.planned_kit_share(o.maintenance_plan_id IS NOT NULL, l.qty_required, 0, k.quantity) AS expected
FROM fleet.service_order o
JOIN fleet.service_order_line l ON l.service_order_id = o.id
LEFT JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = o.maintenance_plan_id AND k.part_id = l.part_id
WHERE o.status = 'completed';
SELECT pg_temp.ok(pg_temp.has_rows('t_pk') AND EXISTS (SELECT 1 FROM t_pk WHERE planned AND qty_planned > 0)
                  AND EXISTS (SELECT 1 FROM t_pk WHERE NOT planned) AND NOT EXISTS (SELECT 1 FROM t_pk WHERE qty_planned <> expected),
                  'ADR 0034 amendment: completing an order sets each line''s planned-kit share (the demo''s planned orders and its repair)');
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM t_pk p LEFT JOIN inventory.service_line_plan s ON s.service_order_line_id = p.id
                              WHERE p.qty_planned > 0 AND s.planned_qty IS DISTINCT FROM p.qty_planned),
                  'STAGE_8_PLAN 14.3: the demo history records every planned-kit share in Inventory, so planned kits stay out of the series');
RESET ROLE;
UPDATE fleet.service_order_line SET qty_planned = 0 WHERE id IN (SELECT id FROM t_pk WHERE qty_planned > 0);
-- Called in its own statement: a check in the same statement would read the snapshot taken before the function's update.
CREATE TEMP TABLE t_pk_backfill AS SELECT fleet.backfill_planned_kit() AS rows;
SELECT pg_temp.ok((SELECT rows FROM t_pk_backfill) = (SELECT count(*) FROM t_pk WHERE qty_planned > 0)
                  AND NOT EXISTS (SELECT 1 FROM t_pk p JOIN fleet.service_order_line l ON l.id = p.id WHERE l.qty_planned <> p.expected),
                  'STAGE_8_PLAN 12.1: the backfill restores the share of orders completed without one, with the live rule');

ROLLBACK;
