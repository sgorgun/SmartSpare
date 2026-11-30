-- =============================================================================
-- T01 — Declarative integrity: keys, CHECK, EXCLUDE, append-only tables,
--       custom business errors. Runs in a transaction that is rolled back.
-- =============================================================================
\ir _helpers.sql
BEGIN;
SET LOCAL ROLE smartspare_owner;
SELECT pg_temp.act_as('admin.smartspare');

-- Keys -----------------------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.machine WHERE vin = 'LX901PNV2026'),
    $$INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year)
      SELECT vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year
      FROM fleet.machine WHERE vin = 'LX901PNV2026'$$,
    '23505', 'US01: duplicate VIN rejected (UNIQUE)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'),
    $$INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
      SELECT brand_id, oem_part_number, 'dup', category_id, uom_id, 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'$$,
    '23505', 'US03: duplicate brand + OEM part number rejected');
SELECT pg_temp.expect_error(
    NOT EXISTS (SELECT 1 FROM catalog.brand WHERE id = 999) AND EXISTS (SELECT 1 FROM ref.part_category WHERE id = 1) AND EXISTS (SELECT 1 FROM ref.unit_of_measure WHERE id = 1),
    $$INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
      VALUES (999, 'X-1000', 'Unknown brand', 1, 1, 1)$$,
    '23503', 'Foreign key: unknown brand rejected');

-- CHECK constraints ---------------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.brand WHERE id = 1) AND EXISTS (SELECT 1 FROM ref.part_category WHERE id = 1) AND EXISTS (SELECT 1 FROM ref.unit_of_measure WHERE id = 1),
    $$INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
      VALUES (1, 'X-1001', 'Negative price', 1, 1, -5)$$,
    '23514', 'CHECK: negative unit cost rejected');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.brand WHERE id = 1) AND EXISTS (SELECT 1 FROM ref.part_category WHERE id = 1) AND EXISTS (SELECT 1 FROM ref.unit_of_measure WHERE id = 1),
    $$INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
      VALUES (1, 'lower case!', 'Bad OEM format', 1, 1, 5)$$,
    '23514', 'CHECK: OEM part number format');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM iam.employee),
    $$INSERT INTO iam.app_user (employee_id, user_name, password_hash) VALUES ((SELECT id FROM iam.employee ORDER BY code LIMIT 1), 'plain.text', 'Secret123!')$$,
    '23514', 'Security: plain-text password rejected');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM iam.employee),
    $$INSERT INTO iam.app_user (employee_id, user_name, password_hash) VALUES ((SELECT id FROM iam.employee ORDER BY code LIMIT 1), 'md5.user', md5('Secret123!'))$$,
    '23514', 'Security: MD5 hash rejected (outdated hashing)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM iam.employee),
    $$INSERT INTO iam.app_user (employee_id, user_name, password_hash) VALUES ((SELECT id FROM iam.employee ORDER BY code LIMIT 1), 'sha1.user', encode(sha256('x'), 'hex'))$$,
    '23514', 'Security: unsalted SHA hex digest rejected');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1),
    $$INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id) VALUES (1, 1)$$,
    '23514', 'CHECK: transfer to the same warehouse rejected');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity)
      VALUES (now(), 1, (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'), 'ISSUE_SALE', 1)$$,
    '23514', 'CHECK: counter sale without document reference rejected (lineage)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821') AND EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, note, adjustment_reason_id)
      VALUES (now(), 1, (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'), 'ADJUSTMENT_IN', 0, 'zero', (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION'))$$,
    '23514', 'CHECK: zero quantity movement rejected');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, note)
      VALUES (now(), 1, (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'), 'ADJUSTMENT_IN', 1, 'no reason')$$,
    '23514', 'ADR 0025: a new stock adjustment needs a reason');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1) AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'CP-4821') AND EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'DAMAGED'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, note, adjustment_reason_id)
      VALUES (now(), 1, (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'), 'ADJUSTMENT_IN', 1, 'found?',
              (SELECT id FROM inventory.adjustment_reason WHERE code = 'DAMAGED'))$$,
    '23514', 'ADR 0025: the reason must allow the direction (DAMAGED is a shortage only)');
SELECT pg_temp.expect_error(
    NOT EXISTS (SELECT 1 FROM forecast.ml_model_version WHERE version_label = 'v9.0'),
    $$INSERT INTO forecast.ml_model_version (algorithm, version_label, training_from, training_to, holdout_from, holdout_to)
      VALUES ('fasttree', 'v9.0', '2025-01-01', '2025-12-31', '2025-06-01', '2026-01-31')$$,
    '23514', 'CHECK: holdout period must be after the training period (R1)');
SELECT pg_temp.expect_error(
    NOT EXISTS (SELECT 1 FROM forecast.ml_model_version WHERE version_label = 'v9.1'),
    $$INSERT INTO forecast.ml_model_version (algorithm, version_label, training_from, training_to, holdout_from, holdout_to, hyperparameters)
      VALUES ('fasttree', 'v9.1', '2025-01-01', '2025-06-30', '2025-07-01', '2025-12-31', '[1,2,3]')$$,
    '23514', 'CHECK: hyperparameters must be a JSON object (structured JSON only)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM forecast.recommendation),
    $$INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id,
        base_demand_qty, maintenance_demand_qty, lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty,
        net_position_qty, recommended_qty, estimated_cost_eur)
      SELECT forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, base_demand_qty, maintenance_demand_qty,
             lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty - 5, recommended_qty, estimated_cost_eur
      FROM forecast.recommendation WHERE kind = 'transfer' LIMIT 1$$,
    '23514', 'NFR08: explanation drivers must add up to the net position');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_balance WHERE on_hand_qty > 0),
    $$UPDATE inventory.stock_balance SET reserved_qty = on_hand_qty + 1
      WHERE (warehouse_id, part_id) = (SELECT warehouse_id, part_id FROM inventory.stock_balance WHERE on_hand_qty > 0 LIMIT 1)$$,
    '23514', 'NFR03: reserved quantity can never exceed on-hand stock');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.transfer_order_line l JOIN inventory.transfer_order t ON t.id = l.transfer_order_id WHERE l.id = (SELECT min(id) FROM inventory.transfer_order_line WHERE proposed_qty IS NOT NULL) AND t.status <> 'proposed'),
    $$UPDATE inventory.transfer_order_line SET quantity = quantity + 1, override_reason = NULL
      WHERE proposed_qty IS NOT NULL AND id = (SELECT min(id) FROM inventory.transfer_order_line WHERE proposed_qty IS NOT NULL)$$,
    'SS300', 'UC01 A2: lines of an approved transfer are frozen');

-- Price history (ADR 0030) -----------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_price),
    $$INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
      SELECT supplier_part_id, valid_from, 1, currency_code FROM procurement.supplier_price LIMIT 1$$,
    '23505', 'ADR 0030: one price per supplier-part and valid_from');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_price),
    $$UPDATE procurement.supplier_price SET unit_price = unit_price + 1 WHERE id = (SELECT min(id) FROM procurement.supplier_price)$$,
    'SS503', 'ADR 0030: a price is never changed');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_price WHERE valid_from <= current_date),
    $$DELETE FROM procurement.supplier_price WHERE id = (SELECT min(id) FROM procurement.supplier_price WHERE valid_from <= current_date)$$,
    'SS503', 'ADR 0030: a price in effect cannot be removed');
INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
SELECT supplier_part_id, current_date + 30, 99.99, 'EUR' FROM procurement.supplier_price ORDER BY id LIMIT 1;
SELECT pg_temp.ok((procurement.price_at((SELECT supplier_part_id FROM procurement.supplier_price ORDER BY id LIMIT 1), current_date + 30)).unit_price = 99.99
                  AND (procurement.price_at((SELECT supplier_part_id FROM procurement.supplier_price ORDER BY id LIMIT 1), current_date)).unit_price <> 99.99,
                  'ADR 0030: the price at a date is the row with the latest valid_from on or before it');
DELETE FROM procurement.supplier_price WHERE valid_from = current_date + 30 AND unit_price = 99.99;
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM procurement.supplier_price WHERE valid_from = current_date + 30 AND unit_price = 99.99),
                  'ADR 0030: a future price not yet in effect may be withdrawn');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_price) AND NOT EXISTS (SELECT 1 FROM ref.currency WHERE code = 'XXX'),
    $$INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
      SELECT supplier_part_id, current_date + 60, 1, 'XXX' FROM procurement.supplier_price LIMIT 1$$,
    '23503', 'ADR 0030: a price carries an ISO 4217 currency of ref.currency');

-- Four-eyes rule as a CHECK -----------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.purchase_order WHERE number = 'PO-2026-000001'),
    $$UPDATE procurement.purchase_order SET approved_by = created_by WHERE number = 'PO-2026-000001'$$,
    '23514', 'US14: PO > EUR 5,000 cannot be approved by its author (CHECK)');

-- Append-only tables ---------------------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_movement),
    $$UPDATE inventory.stock_movement SET quantity = quantity + 1 WHERE id = (SELECT min(id) FROM inventory.stock_movement)$$, '42501', 'Ledger is append-only (UPDATE blocked by trigger, even for the owner)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_movement),
    $$DELETE FROM inventory.stock_movement WHERE id = (SELECT min(id) FROM inventory.stock_movement)$$, '42501', 'Ledger is append-only (DELETE blocked)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM audit.audit_log),
    $$DELETE FROM audit.audit_log WHERE id = (SELECT min(id) FROM audit.audit_log)$$, '42501', 'US18: audit trail is immutable (DELETE blocked)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.engine_hours_reading),
    $$UPDATE fleet.engine_hours_reading SET reading_hours = 1 WHERE id = (SELECT min(id) FROM fleet.engine_hours_reading)$$, '42501', 'Engine-hour readings cannot be edited');

-- Business rules with custom SQLSTATEs ------------------------------------------------
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_balance WHERE on_hand_qty > 0),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, external_doc_ref)
      SELECT now(), b.warehouse_id, b.part_id, 'ISSUE_SALE', b.available_qty + 1, 'POS-TEST'
      FROM inventory.stock_balance b WHERE b.on_hand_qty > 0 LIMIT 1$$,
    'SS200', 'NFR03: issue exceeding available stock rejected (no negative stock)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_movement WHERE movement_type_code = 'OPENING_BALANCE'),
    $$INSERT INTO inventory.demand_exception (movement_id, movement_occurred_at, reason)
      SELECT id, occurred_at, 'not a demand line' FROM inventory.stock_movement WHERE movement_type_code = 'OPENING_BALANCE' LIMIT 1$$,
    '23514', 'US08: only demand movements can be flagged exceptional');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.transfer_order WHERE status = 'received'),
    $$UPDATE inventory.transfer_order SET status = 'approved' WHERE status = 'received'$$,
    'SS300', 'State machine: received -> approved is not a valid transition');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.purchase_order WHERE status = 'draft'),
    $$UPDATE procurement.purchase_order SET status = 'received' WHERE status = 'draft'$$,
    'SS300', 'State machine: draft PO cannot jump to received');

-- Partitioning ----------------------------------------------------------------------
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, note, adjustment_reason_id)
SELECT TIMESTAMPTZ '2027-03-15 10:00+02', 1, (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821'), 'ADJUSTMENT_IN', 1, 'partition routing test',
       (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION');
SELECT pg_temp.ok(
    (SELECT tableoid::regclass::text FROM inventory.stock_movement WHERE note = 'partition routing test') = 'inventory.stock_movement_202703',
    'Partitioning: a March 2027 movement is stored in partition stock_movement_202703');

-- Document numbers ---------------------------------------------------------------------
SELECT pg_temp.ok((SELECT bool_and(number ~ '^TR-\d{4}-\d{6}$') FROM inventory.transfer_order), 'Document numbers: TR-YYYY-NNNNNN format');
SELECT pg_temp.ok(
    (SELECT count(*) = max(substr(number, 9)::int) FROM inventory.transfer_order WHERE number LIKE 'TR-' || extract(year FROM now()) || '-%'),
    'Document numbers are gap-less within a year');

-- #69: the regex of ck_app_user_user_name matches case-insensitively on citext; the CHECK also keeps names lower-case.
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM iam.app_user WHERE user_name = 'tomas.radzevicius'),$$UPDATE iam.app_user SET user_name = 'Tomas.Radzevicius' WHERE user_name = 'tomas.radzevicius'$$,
                            '23514', 'CHECK: user names are stored in lower case (#69)');

-- ADR 0027 (PR 7i2a): part analogue rules hold in the database (SS502). Four fresh parts; 2 supersedes 1.
INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
SELECT b.id, 'T01-AN-' || n, 'Analogue rule part', c.id, u.id, 1
FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u, generate_series(1, 4) AS n
WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS';
INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id)
SELECT 'supersedes', (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-2'), (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-1');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'T01-AN-3'),$$INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id)
    SELECT 'interchangeable', id, id FROM catalog.part WHERE oem_part_number = 'T01-AN-3'$$, 'SS502', 'ADR 0027: a part cannot be its own analogue');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.part_analogue a JOIN catalog.part p ON p.id = a.part_id JOIN catalog.part q ON q.id = a.analogue_part_id WHERE p.oem_part_number = 'T01-AN-2' AND q.oem_part_number = 'T01-AN-1'),$$INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id)
    SELECT 'interchangeable', (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-1'), (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-2')$$,
    'SS502', 'ADR 0027: one link per pair, whatever its type');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'T01-AN-3') AND EXISTS (SELECT 1 FROM catalog.part_analogue a JOIN catalog.part p ON p.id = a.analogue_part_id WHERE a.link_type = 'supersedes' AND p.oem_part_number = 'T01-AN-1'),$$INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id)
    SELECT 'supersedes', (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-3'), (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-1')$$,
    'SS502', 'ADR 0027: a part has at most one successor');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.part_analogue a JOIN catalog.part p ON p.id = a.part_id JOIN catalog.part q ON q.id = a.analogue_part_id WHERE a.link_type = 'supersedes' AND p.oem_part_number = 'T01-AN-2' AND q.oem_part_number = 'T01-AN-1'),$$INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id)
    SELECT 'supersedes', (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-1'), (SELECT id FROM catalog.part WHERE oem_part_number = 'T01-AN-2')$$,
    'SS502', 'ADR 0027: a supersession cannot close a cycle');


-- ADR 0029: Fleet refuses an archived hub, reading its warehouse copy (the database side of the API check).
UPDATE fleet.warehouse_snapshot SET is_archived = true
 WHERE warehouse_id = (SELECT home_warehouse_id FROM fleet.machine WHERE status = 'active' ORDER BY id LIMIT 1);
SELECT pg_temp.expect_error(
    (SELECT w.is_archived FROM fleet.machine m JOIN fleet.warehouse_snapshot w ON w.warehouse_id = m.home_warehouse_id WHERE m.status = 'active' ORDER BY m.id LIMIT 1),$$INSERT INTO fleet.service_order (machine_id, warehouse_id, trigger_engine_hours, created_by)
    SELECT m.id, m.home_warehouse_id, m.current_engine_hours, '00000000-0000-4000-8000-000000000001'
    FROM fleet.machine m WHERE m.status = 'active' ORDER BY m.id LIMIT 1$$,
    'SS500', 'ADR 0029: no new service order at an archived hub');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.warehouse_snapshot WHERE is_archived) AND EXISTS (SELECT 1 FROM fleet.machine WHERE home_warehouse_id NOT IN (SELECT warehouse_id FROM fleet.warehouse_snapshot WHERE is_archived)),$$UPDATE fleet.machine SET home_warehouse_id = (SELECT warehouse_id FROM fleet.warehouse_snapshot WHERE is_archived LIMIT 1)
    WHERE id = (SELECT max(id) FROM fleet.machine WHERE home_warehouse_id <> (SELECT warehouse_id FROM fleet.warehouse_snapshot WHERE is_archived LIMIT 1))$$,
    'SS500', 'ADR 0029: a machine cannot be moved to an archived home hub');
SELECT pg_temp.ok((SELECT count(*) FROM (SELECT fleet.require_hub_not_archived(32000::smallint, 'hub')) x) = 1,
                  'ADR 0029: a hub missing from the copy is not known to be archived and is allowed');

ROLLBACK;
