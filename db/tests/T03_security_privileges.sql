-- =============================================================================
-- T03 — Roles and privileges (least privilege, masking, no superuser).
-- =============================================================================
\ir _helpers.sql
BEGIN;

SELECT pg_temp.ok((SELECT count(*) = 0 FROM util.v_privilege_findings), 'Privilege self-check returns no findings');
SELECT pg_temp.ok((SELECT NOT bool_or(rolsuper OR rolcreaterole OR rolcreatedb OR rolbypassrls) FROM pg_roles
                   WHERE rolname IN ('smartspare_api', 'smartspare_jobs', 'smartspare_reporting', 'smartspare_migrator',
                                     'smartspare_identity', 'smartspare_inventory', 'smartspare_fleet',
                                     'smartspare_procurement', 'smartspare_forecasting')),
                  'No application login is superuser / CREATEROLE / CREATEDB / BYPASSRLS');
SELECT pg_temp.ok((SELECT count(*) = 5 FROM pg_roles r
                   WHERE r.rolname IN ('smartspare_identity', 'smartspare_inventory', 'smartspare_fleet',
                                       'smartspare_procurement', 'smartspare_forecasting')
                     AND r.rolcanlogin AND r.rolconnlimit BETWEEN 1 AND 10
                     AND pg_has_role(r.rolname, 'app_write', 'MEMBER')
                     AND NOT pg_has_role(r.rolname, 'app_admin', 'USAGE')
                     AND NOT pg_has_role(r.rolname, 'smartspare_owner', 'MEMBER')
                     AND has_database_privilege(r.rolname, current_database(), 'CONNECT')),
                  'Service logins (ADR 0015) can connect, write through app_write, and never hold admin or owner privileges');
SELECT pg_temp.ok((SELECT array_agg(r.rolname ORDER BY r.rolname) FROM pg_roles r
                    WHERE r.rolcanlogin AND NOT r.rolsuper AND pg_has_role(r.rolname, 'app_admin', 'SET')
                      AND r.rolname NOT IN ('smartspare_migrator')) = ARRAY['smartspare_api', 'smartspare_identity']::name[]
                  AND NOT pg_has_role('smartspare_api', 'app_admin', 'USAGE')
                  AND NOT pg_has_role('smartspare_identity', 'app_admin', 'USAGE'),
                  'Only the API and Identity logins may switch to app_admin (user administration, #46), and neither inherits it');
SELECT pg_temp.ok(pg_has_role('smartspare_forecasting', 'app_ml', 'MEMBER')
                  AND pg_has_role('smartspare_reporting', 'app_audit', 'MEMBER')
                  AND NOT pg_has_role('smartspare_reporting', 'app_write', 'MEMBER'),
                  'Forecasting service has app_ml; Reporting service reads (app_read, app_audit) and never writes');
SELECT pg_temp.ok((SELECT count(*) = 0 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                   WHERE p.prosecdef AND n.nspname NOT IN ('pg_catalog', 'information_schema')
                     AND NOT EXISTS (SELECT 1 FROM unnest(p.proconfig) c WHERE c LIKE 'search_path=%')),
                  'Every SECURITY DEFINER function pins search_path');
SELECT pg_temp.ok((SELECT rolpassword IS NULL OR rolpassword LIKE 'SCRAM-SHA-256$%' FROM pg_authid WHERE rolname = 'smartspare_api'),
                  'DB login passwords stored as SCRAM-SHA-256 (not MD5)');

-- app_read (reporting): business data yes, personal data only masked ----------------
SET LOCAL ROLE smartspare_reporting;
SELECT pg_temp.ok((SELECT count(*) > 0 FROM inventory.v_stock_overview), 'app_read: reads stock overview');
SELECT pg_temp.expect_denied($$SELECT email FROM iam.employee LIMIT 1$$, 'app_read: cannot read the employee''s e-mail column');
SELECT pg_temp.expect_denied($$SELECT password_hash FROM iam.app_user LIMIT 1$$, 'app_read: cannot read password hashes');
SELECT pg_temp.ok((SELECT email_masked IS NULL AND full_name_masked = 'T. R.' AND phone_masked IS NULL
                   FROM iam.v_app_user_masked WHERE user_name = 'tomas.radzevicius'), 'app_read: masked name / e-mail / phone');
SELECT pg_temp.expect_denied($$UPDATE catalog.part SET unit_cost = 0 WHERE false$$, 'app_read: no write access');
SELECT pg_temp.expect_denied($$SELECT * FROM audit.audit_log LIMIT 1$$, 'app_read: no access to the audit trail');
SELECT pg_temp.ok((SELECT count(*) >= 0 FROM audit.record_history('inventory.adjustment_reason', '1', 1, 10)),
                  'ADR 0025: app_read reads the history of an allow-listed catalogue record');
SELECT pg_temp.expect_error(NOT EXISTS (SELECT 1 FROM audit.history_table WHERE table_name = 'iam.app_user'),
    $$SELECT * FROM audit.record_history('iam.app_user', '1', 1, 10)$$, '42501', 'ADR 0025: no history of a table that is not on the allow-list');
SELECT pg_temp.expect_denied($$SELECT * FROM raw.import_batch LIMIT 1$$, 'app_read: no access to the raw layer');

-- app_write (API) ------------------------------------------------------------------------
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.expect_denied($$UPDATE inventory.stock_balance SET on_hand_qty = 999 WHERE false$$, 'app_write: balances cannot be changed directly (only via ledger triggers)');
SELECT pg_temp.expect_denied($$INSERT INTO inventory.stock_reservation (warehouse_id, part_id, quantity, status, expires_at, transfer_order_line_id) VALUES (1, 1, 1, 'soft', now(), 1)$$, 'app_write: reservations only through business functions');
SELECT pg_temp.expect_denied($$UPDATE inventory.transfer_order SET status = 'received' WHERE false$$, 'app_write: status column not updatable (workflow functions only)');
SELECT pg_temp.expect_denied($$DELETE FROM audit.audit_log WHERE false$$, 'app_write: cannot delete audit records');
SELECT pg_temp.expect_denied($$UPDATE inventory.stock_movement SET quantity = 1 WHERE false$$, 'app_write: ledger not updatable');
SELECT pg_temp.expect_denied($$CREATE TABLE public.hack (id int)$$, 'app_write: cannot create objects (no DDL)');
SELECT pg_temp.expect_denied($$SELECT iam.anonymise_user(gen_random_uuid())$$, 'app_write: cannot run admin-only functions');
SELECT pg_temp.expect_denied($$INSERT INTO iam.employee_responsibility (record_kind, record_id, employee_id, assignment_role) SELECT 'warehouse', 1, id, 'KEEPER' FROM iam.employee LIMIT 1$$, 'ADR 0026: rights projection not writable directly (only iam.apply_responsibilities)');
SELECT pg_temp.expect_denied($$DELETE FROM iam.employee_responsibility WHERE false$$, 'ADR 0026: rights projection rows cannot be deleted directly');
SELECT pg_temp.expect_denied($$UPDATE iam.responsibility_source SET source_occurred_at = now() WHERE false$$, 'ADR 0026: projection watermark not writable directly');
SET LOCAL ROLE smartspare_inventory;
SELECT pg_temp.expect_denied($$SELECT iam.apply_responsibilities('warehouse', 1::smallint, now(), '{}', '{}')$$, 'ADR 0026: only the Identity logins may apply responsibility changes');
SELECT pg_temp.expect_denied($$SELECT fleet.apply_warehouses(now(), '{}', '{}', '{}', '{}', '{}')$$, 'ADR 0029: only the Fleet logins may apply warehouse changes to Fleet''s copy');
SELECT pg_temp.expect_denied($$SELECT fleet.apply_employees(now(), '{}', '{}', '{}', '{}', '{}')$$, 'ADR 0029 amendment 2: only the Fleet logins may apply employee changes to Fleet''s copy');
SET LOCAL ROLE smartspare_fleet;
SELECT pg_temp.expect_denied($$SELECT iam.apply_warehouses(now(), '{}', '{}', '{}', '{}', '{}')$$, 'ADR 0029: only the Identity logins may apply warehouse changes to Identity''s copy');
SELECT pg_temp.expect_denied($$SELECT inventory.apply_fleet_hub_references(now(), '{}', '{}', '{}', '{}')$$, 'ADR 0029: only the Inventory logins may apply Fleet''s hub references');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.expect_denied($$INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at) VALUES (32000, 'X', 'X', false, false, now())$$, 'ADR 0029: Fleet''s warehouse copy not writable directly (only fleet.apply_warehouses)');
SELECT pg_temp.expect_denied($$UPDATE iam.warehouse_snapshot SET is_archived = true WHERE false$$, 'ADR 0029: Identity''s warehouse copy not writable directly (only iam.apply_warehouses)');
SELECT pg_temp.expect_denied($$DELETE FROM inventory.fleet_hub_reference WHERE false$$, 'ADR 0029: the Fleet hub references not writable directly (only inventory.apply_fleet_hub_references)');
SELECT pg_temp.expect_denied($$UPDATE inventory.employee_snapshot SET display_name = 'X' WHERE false$$, 'ADR 0029: Inventory''s employee copy not writable directly (only inventory.apply_employees)');
SET LOCAL ROLE smartspare_identity;
SELECT pg_temp.expect_denied($$SELECT inventory.apply_employees(now(), '{}', '{}', '{}', '{}', '{}')$$, 'ADR 0029: only the Inventory logins may apply employee changes to Inventory''s copy');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'UTN') AND NOT EXISTS (SELECT 1 FROM inventory.warehouse_responsible r JOIN inventory.warehouse w ON w.id = r.warehouse_id WHERE w.code = 'UTN' AND r.employee_id = '00000000-0000-4000-8000-000000000011'),$$INSERT INTO inventory.warehouse_responsible (warehouse_id, employee_id, record_kind, assignment_role)
                              SELECT w.id, '00000000-0000-4000-8000-000000000011', 'warehouse', 'KEEPER' FROM inventory.warehouse w WHERE w.code = 'UTN'$$,
                            'SS301', 'ADR 0028/0029: nobody gives themselves a rights-bearing assignment, checked in the database from the employee copy');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.ok((SELECT count(*) = 12 AND bool_and(coalesce(pg_temp.identity_v3_iterations(password_hash), 0) >= 220000)
                   FROM iam.app_user WHERE id::text LIKE '00000000-0000-4000-8000-0000000000__' AND anonymised_at IS NULL),
                  'app_write: reads the Identity V3 hashes of the demo users for login (PBKDF2-HMAC-SHA512, >= 220,000 iterations)');
SELECT pg_temp.act_as('jonas.balciunas');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.PurchaseOrder.Approve') AND EXISTS (SELECT 1 FROM procurement.purchase_order WHERE id = 1),$$SELECT procurement.approve_purchase_order(1)$$, 'SS301', 'DB-level RBAC: a service engineer cannot approve POs');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.PurchaseOrder.Approve') AND EXISTS (SELECT 1 FROM procurement.purchase_order WHERE id = 1),$$SELECT procurement.return_purchase_order_to_draft(1, 'T03')$$, 'SS301',
                            'PR 7o2: returning a purchase order to draft needs Procurement.PurchaseOrder.Approve in the database too');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.PurchaseOrder.Receive')
      AND EXISTS (SELECT 1 FROM procurement.purchase_order WHERE status IN ('approved', 'exported', 'partially_received')),
    $$SELECT procurement.post_goods_receipt(po.supplier_id, po.warehouse_id, NULL,
                                           ARRAY[(SELECT min(l.id) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id)], ARRAY[1]::numeric[])
      FROM procurement.purchase_order po WHERE po.status IN ('approved', 'exported', 'partially_received') ORDER BY po.id LIMIT 1$$,
    'SS301', 'PR 7q1 (ADR 0031): posting a goods receipt needs Procurement.PurchaseOrder.Receive in the database too');
SELECT pg_temp.expect_denied($$INSERT INTO procurement.goods_receipt (supplier_id, warehouse_id, received_at, posted_by) VALUES (1, 1, now(), gen_random_uuid())$$,
                             'PR 7q1 (ADR 0031): no application role writes a goods receipt except through procurement.post_goods_receipt');
-- X1 (#11), ADR 0028: util.require_permission trusts the session permissions set by SessionContextInterceptor, not
-- iam (MODULE_MAPPING 3.6), and never a role code.
SELECT pg_temp.act_as('vida.mockute');                    -- SPONSOR in iam
SELECT set_config('app.user_permissions', '', false);
SELECT pg_temp.expect_error(
    cardinality(util.current_app_permissions()) = 0,$$SELECT util.require_permission('Procurement.PurchaseOrder.Approve')$$, 'SS301',
                            'DB-level permissions read the session: no permission in app.user_permissions, no access (#11)');
SELECT set_config('app.user_permissions', 'Procurement.PurchaseOrder.Approve', false);
SELECT pg_temp.ok(util.require_permission('Procurement.PurchaseOrder.Approve') = util.current_app_user(),
                  'DB-level permissions: a permission in app.user_permissions passes util.require_permission (#11)');
-- ADR 0028: a brand-manager assignment carries approval rights. The planner edits brand records (Inventory.Brand.Edit)
-- but the database refuses their assignment write too, not only the endpoint; the administrator passes.
SELECT pg_temp.act_as('ignas.zukauskas');                 -- INVENTORY_PLANNER
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Brand.ManageAssignments') AND EXISTS (SELECT 1 FROM catalog.brand) AND EXISTS (SELECT 1 FROM iam.employee),
    $$INSERT INTO catalog.brand_responsible (brand_id, employee_id, assignment_role)
      SELECT b.id, e.id, 'BRAND_MANAGER' FROM catalog.brand b, iam.employee e ORDER BY b.id, e.id LIMIT 1$$,
    'SS301', 'ADR 0028: a planner cannot write a brand-manager assignment in the database (Inventory.Brand.ManageAssignments)');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Warehouse.ManageAssignments'),$$DELETE FROM inventory.warehouse_responsible WHERE false$$, 'SS301',
                            'ADR 0028: a planner cannot remove warehouse responsibles in the database (Inventory.Warehouse.ManageAssignments)');
-- PR 7i1: the parts catalogue's database rules hold for the application login, not only behind the API.
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_balance b JOIN catalog.part p ON p.id = b.part_id WHERE b.on_hand_qty > 0 AND NOT p.is_archived),
    $$UPDATE catalog.part SET is_archived = true, archived_at = now()
      WHERE id = (SELECT part_id FROM inventory.stock_balance WHERE on_hand_qty > 0 ORDER BY part_id LIMIT 1)$$,
    'SS501', 'PR 7i1: a part with stock on hand cannot be archived, whoever writes it');
-- PR 7i1 follow-up: every reason of the API's archive guard holds in the database too. Prepared as the owner: a part
-- without stock on an open transfer, and a kit hold on a stocked part.
RESET ROLE;
INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
SELECT b.id, 'T03-PARITY-1', 'Part on an open transfer', c.id, u.id, 1
FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS';
INSERT INTO inventory.transfer_order (number, from_warehouse_id, to_warehouse_id)
SELECT 'TR-2099-990001', f.id, t.id FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'PNV';
INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity)
SELECT o.id, p.id, 1 FROM inventory.transfer_order o, catalog.part p WHERE o.number = 'TR-2099-990001' AND p.oem_part_number = 'T03-PARITY-1';
INSERT INTO inventory.stock_reservation (warehouse_id, part_id, quantity, status, expires_at, service_order_line_id)
SELECT b.warehouse_id, b.part_id, 1, 'soft', now() + interval '1 day', 990001
FROM inventory.stock_balance b WHERE b.on_hand_qty - b.reserved_qty >= 1 ORDER BY b.part_id, b.warehouse_id LIMIT 1;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'T03-PARITY-1' AND NOT is_archived),
    $$UPDATE catalog.part SET is_archived = true, archived_at = now() WHERE oem_part_number = 'T03-PARITY-1'$$,
    'SS501', '1 open transfer(s)', 'PR 7i1: a part on an open transfer cannot be archived in the database either');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM inventory.stock_reservation WHERE service_order_line_id = 990001),
    $$UPDATE catalog.part SET is_archived = true, archived_at = now()
      WHERE id = (SELECT part_id FROM inventory.stock_reservation WHERE service_order_line_id = 990001)$$,
    'SS501', 'kit hold(s) for service orders', 'PR 7i1: a part with a kit hold cannot be archived in the database either');
INSERT INTO catalog.brand (code, name, country_code, is_archived, archived_at) VALUES ('T03ARCH', 'Archived brand', 'DE', true, now());
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM catalog.brand WHERE code = 'T03ARCH' AND is_archived),
    $$INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost)
      SELECT b.id, 'T03-ARCHIVED-1', 'Part of an archived brand', c.id, u.id, 1
      FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u
      WHERE b.code = 'T03ARCH' AND c.code = 'OIL_FILTER' AND u.code = 'PCS'$$,
    'SS500', 'PR 7i1: a new part cannot name an archived brand, whoever writes it');
SELECT pg_temp.act_as('egle.stankeviciute');             -- WAREHOUSE_KEEPER
SELECT pg_temp.expect_error(
    pg_temp.holds('Procurement.PurchaseOrder.Receive') AND NOT pg_temp.holds('Organisation.Scope.AllHubs')
      AND EXISTS (SELECT 1 FROM procurement.purchase_order po JOIN inventory.warehouse w ON w.id = po.warehouse_id
                  WHERE w.code = 'VLN' AND po.status IN ('approved', 'exported', 'partially_received')),
    $$SELECT procurement.post_goods_receipt(po.supplier_id, po.warehouse_id, NULL,
                                           ARRAY[(SELECT min(l.id) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id)], ARRAY[1]::numeric[])
      FROM procurement.purchase_order po JOIN inventory.warehouse w ON w.id = po.warehouse_id
      WHERE w.code = 'VLN' AND po.status IN ('approved', 'exported', 'partially_received') ORDER BY po.id LIMIT 1$$,
    'SS302', 'PR 7q1 (ADR 0031): a keeper of KLP cannot receive goods at VLN, in the database too');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Part.Edit'),$$DELETE FROM catalog.part_responsible WHERE false$$, 'SS301',
                            'PR 7i1b: a keeper cannot change part responsibles in the database (Inventory.Part.Edit)');
SELECT pg_temp.act_as('admin.smartspare');
DELETE FROM catalog.brand_responsible WHERE false;
SELECT pg_temp.ok(true, 'ADR 0028: the administrator holds Inventory.Brand.ManageAssignments and writes brand assignments');
SELECT set_config('app.user_roles', 'ADMINISTRATOR', false);
SELECT set_config('app.user_permissions', '', false);
SELECT pg_temp.expect_error(
    current_setting('app.user_roles') = 'ADMINISTRATOR' AND NOT pg_temp.holds('Organisation.Scope.AllHubs') AND EXISTS (SELECT 1 FROM inventory.warehouse WHERE id = 1),$$SELECT util.require_hub(1::smallint)$$, 'SS302',
                            'ADR 0028: the ADMINISTRATOR role code alone opens no hub; Organisation.Scope.AllHubs does');
SELECT pg_temp.ok((SELECT count(*) = 0 FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                   WHERE n.nspname IN ('iam', 'inventory', 'fleet', 'procurement', 'forecast') AND p.prokind = 'f'
                     AND pg_get_functiondef(p.oid) LIKE '%util.require_role(%'),
                  'ADR 0028: no business function checks a role code any more');
-- Only Identity and Reporting SQL reads iam (MODULE_MAPPING 3.6, STAGE_3_PLAN exit criterion 4): no function outside
-- iam names it (the suite's own pg_temp helpers aside), and the only views on it are Reporting's masked audit view,
-- Reporting's data-quality view (it counts parked events in iam.outbox_message, #31); Procurement's overview became
-- module-local in PR 7o2 (X14), the recommendation explanation in PR 8h (X17).
SELECT pg_temp.ok((SELECT array_agg(obj ORDER BY obj) FROM (
                     SELECT n.nspname || '.' || p.proname
                       FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                      WHERE n.nspname <> 'iam' AND n.nspname !~ '^(pg_|information_schema$)' AND p.prosrc ~ 'iam[.]'
                     UNION
                     SELECT vn.nspname || '.' || v.relname
                       FROM pg_depend d JOIN pg_rewrite r ON r.oid = d.objid
                       JOIN pg_class v ON v.oid = r.ev_class JOIN pg_namespace vn ON vn.oid = v.relnamespace
                       JOIN pg_class t ON t.oid = d.refobjid JOIN pg_namespace tn ON tn.oid = t.relnamespace
                      WHERE tn.nspname = 'iam' AND vn.nspname <> 'iam') s(obj))
                  = ARRAY['mart.v_audit_log_masked', 'mart.v_data_quality'],   -- 9d: the masked audit view moved to mart
                  'Only Identity and Reporting SQL reads iam: no other function, Reporting''s masked audit and data-quality views');

-- PR 7q2 (MODULE_MAPPING X12, ADR 0031 decision 8): no Procurement function writes another module's schema; the goods
-- receipt reaches Inventory's stock only through GoodsReceiptPosted.
SELECT pg_temp.ok((SELECT coalesce(string_agg(p.proname, ', '), '') FROM pg_proc p JOIN pg_namespace n ON n.oid = p.pronamespace
                   WHERE n.nspname = 'procurement' AND p.prosrc ~* '(insert\s+into|update|delete\s+from)\s+(inventory|catalog|fleet|iam|forecast)\.') = '',
                  'PR 7q2 (X12): no Procurement function writes another module''s schema');
SELECT pg_temp.expect_denied($$INSERT INTO inventory.goods_receipt_posting (goods_receipt_line_id, goods_receipt_id, receipt_number, purchase_order_line_id,
                                 warehouse_id, part_id, quantity, unit_cost, movement_occurred_at) VALUES (-1, -1, 'GR-2099-000001', -1, 1, 1, 1, 1, now())$$,
                             'PR 7q2: the posting table is written only by inventory.post_goods_receipt');

-- PR 7j2 (plan 12.2): warehouses on the catalogue mechanism. A new warehouse is writable only with "any hub"
-- (Organisation.Scope.AllHubs) until a keeper is assigned; the code is fixed for everyone; archiving is refused in the
-- database for the API's reasons; an archived hub with open Fleet references shows in the detection view.
RESET ROLE;
INSERT INTO inventory.warehouse (code, name, city) VALUES ('TNEW', 'T03 new hub', 'Test');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('egle.stankeviciute');             -- WAREHOUSE_KEEPER of KLP
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'TNEW') AND NOT pg_temp.holds('Organisation.Scope.AllHubs'),$$SELECT util.require_hub((SELECT id FROM inventory.warehouse WHERE code = 'TNEW'))$$, 'SS302',
                            'PR 7j2: a keeper of another hub cannot write at a new warehouse');
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.ok(util.require_hub((SELECT id FROM inventory.warehouse WHERE code = 'TNEW')) = util.current_app_user(),
                  'PR 7j2: Organisation.Scope.AllHubs writes at a new warehouse before any keeper is assigned');
SELECT pg_temp.expect_denied($$UPDATE inventory.warehouse SET code = 'TNEX' WHERE code = 'TNEW'$$, 'PR 7j2: the warehouse code is fixed for everyone (no UPDATE grant on the column)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'VLN' AND NOT is_archived),$$UPDATE inventory.warehouse SET is_archived = true, archived_at = now() WHERE code = 'VLN'$$, 'SS501',
                            'PR 7j2: the database refuses to archive a warehouse in use (VLN: central hub, stock, transfers)');
UPDATE inventory.warehouse SET is_archived = true, archived_at = now() WHERE code = 'TNEW';
SELECT pg_temp.ok((SELECT is_archived FROM inventory.warehouse WHERE code = 'TNEW'), 'PR 7j2: an unused warehouse is archived');
-- #315: the brand and manufacturer archive guards have their database twin (one reason function for the API and the trigger).
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM catalog.brand b JOIN catalog.part p ON p.brand_id = b.id AND NOT p.is_archived WHERE b.code = 'CLAAS' AND NOT b.is_archived),
    $$UPDATE catalog.brand SET is_archived = true, archived_at = now() WHERE code = 'CLAAS'$$,
    'SS501', 'active part(s)', '#315: a brand with active parts cannot be archived, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM catalog.brand_responsible r JOIN catalog.brand b ON b.id = r.brand_id WHERE NOT b.is_archived),
    $$UPDATE catalog.brand SET is_archived = true, archived_at = now()
      WHERE id = (SELECT r.brand_id FROM catalog.brand_responsible r JOIN catalog.brand b ON b.id = r.brand_id WHERE NOT b.is_archived ORDER BY r.brand_id LIMIT 1)$$,
    'SS501', 'responsible employee(s)', '#315: a brand with responsible employees cannot be archived, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM catalog.manufacturer m JOIN catalog.part p ON p.manufacturer_id = m.id AND NOT p.is_archived WHERE NOT m.is_archived),
    $$UPDATE catalog.manufacturer SET is_archived = true, archived_at = now()
      WHERE id = (SELECT p.manufacturer_id FROM catalog.part p JOIN catalog.manufacturer m ON m.id = p.manufacturer_id
                  WHERE NOT p.is_archived AND NOT m.is_archived ORDER BY p.manufacturer_id LIMIT 1)$$,
    'SS501', 'active part(s)', '#315: a manufacturer with active parts cannot be archived, in the database too');
INSERT INTO catalog.brand (code, name, country_code) VALUES ('T03B', 'T03 unused brand', 'DE');
UPDATE catalog.brand SET is_archived = true, archived_at = now() WHERE code = 'T03B';
SELECT pg_temp.ok((SELECT is_archived FROM catalog.brand WHERE code = 'T03B'), '#315: an unused brand is archived');
RESET ROLE;
INSERT INTO inventory.fleet_hub_reference (record_kind, record_id, warehouse_id, is_open, source_occurred_at)
SELECT 'machine', -1, id, true, now() FROM inventory.warehouse WHERE code = 'TNEW';
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.ok((SELECT active_machines = 1 FROM inventory.v_archived_hub_in_use WHERE code = 'TNEW'),
                  'ADR 0029: an archived hub with an open Fleet reference shows in inventory.v_archived_hub_in_use');

-- PR 7p2 (X13): Inventory's expected receipts are read-only for the application roles; only the module's logins apply
-- Procurement's events, through the two SECURITY DEFINER functions.
SELECT pg_temp.expect_denied($$UPDATE inventory.expected_receipt SET open_qty = 1 WHERE false$$, 'PR 7p2: the expected receipts are not writable directly');
SELECT pg_temp.ok(NOT has_function_privilege('app_write', 'inventory.apply_purchase_order_released(timestamptz, bigint, text, integer, smallint, date, integer, bigint[], bigint[], numeric[])', 'EXECUTE')
                  AND NOT has_function_privilege('app_read', 'inventory.apply_purchase_order_closed(timestamptz, bigint, text, integer)', 'EXECUTE'),
                  'PR 7p2: only the Inventory logins may apply purchase-order events');

-- PR 7j2b: a route's pair never changes, and a route with an open transfer in its direction can be neither changed nor
-- archived (the demo data has open transfers).
SELECT pg_temp.expect_denied($$UPDATE inventory.warehouse_route SET to_warehouse_id = from_warehouse_id WHERE false$$, 'PR 7j2b: the pair of a route is fixed (no UPDATE grant on the key columns)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.transfer_order t JOIN inventory.warehouse_route r ON (r.from_warehouse_id, r.to_warehouse_id) = (t.from_warehouse_id, t.to_warehouse_id) WHERE t.status IN ('proposed', 'approved', 'dispatched')),$$UPDATE inventory.warehouse_route r SET transit_hours = r.transit_hours + 1
                              WHERE (r.from_warehouse_id, r.to_warehouse_id) = (SELECT t.from_warehouse_id, t.to_warehouse_id FROM inventory.transfer_order t
                                                                                WHERE t.status IN ('proposed', 'approved', 'dispatched') ORDER BY t.id LIMIT 1)$$,
                            'SS501', 'PR 7j2b: a route with an open transfer in its direction cannot be changed, in the database too');

-- ADR 0030 (PR 7k1): no application role may update a price.
SELECT pg_temp.ok(NOT has_table_privilege('app_write', 'procurement.supplier_price', 'UPDATE'),
                  'ADR 0030: app_write holds no UPDATE on supplier prices (append-only history)');

-- PR 7k2 (ADR 0030 decisions 5 to 7): suppliers are maintained only with the supplier permissions (the Administrator by
-- default), archiving is refused while a supplier is in use, and contact persons are personal data.
SELECT pg_temp.act_as('egle.stankeviciute');             -- WAREHOUSE_KEEPER: reads suppliers, maintains none
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Create') AND NOT EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'T03-SUP'),$$INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('T03-SUP', 'T03 supplier', 'DE', 10)$$,
                            'SS301', 'ADR 0030: only Procurement.Supplier.Create adds a supplier, in the database too');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'BALTIC-AP'),$$UPDATE procurement.supplier SET default_lead_time_days = 9 WHERE code = 'BALTIC-AP'$$,
                            'SS301', 'ADR 0030: only Procurement.Supplier.Edit changes a supplier, in the database too');
SELECT pg_temp.act_as('admin.smartspare');
INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('T03-SUP', 'T03 supplier', 'DE', 10);
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.purchase_order WHERE status IN ('draft', 'pending_approval', 'approved')),
    $$UPDATE procurement.supplier SET is_archived = true, archived_at = now()
      WHERE id = (SELECT po.supplier_id FROM procurement.purchase_order po WHERE po.status IN ('draft', 'pending_approval', 'approved') ORDER BY po.id LIMIT 1)$$,
    'SS501', 'open purchase order(s)', 'ADR 0030: a supplier with open purchase orders cannot be archived, in the database too');
RESET ROLE;
UPDATE procurement.supplier_part SET is_preferred = false WHERE part_id = (SELECT min(part_id) FROM procurement.supplier_part);
INSERT INTO procurement.supplier_part (supplier_id, part_id, supplier_part_number, moq, pack_size, lead_time_days, is_preferred)
SELECT s.id, sp.part_id, 'T03-' || sp.part_id, sp.moq, sp.pack_size, sp.lead_time_days, true
FROM procurement.supplier s, procurement.supplier_part sp
WHERE s.code = 'T03-SUP' AND sp.part_id = (SELECT min(part_id) FROM procurement.supplier_part) LIMIT 1;
INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
SELECT min(part_id), 'T03', 'T03', 'T03 part', true, now() FROM procurement.supplier_part ON CONFLICT (part_id) DO NOTHING;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id WHERE s.code = 'T03-SUP' AND NOT s.is_archived AND sp.is_preferred),$$UPDATE procurement.supplier SET is_archived = true, archived_at = now() WHERE code = 'T03-SUP'$$,
    'SS501', 'primary supplier of 1 active part', 'ADR 0030: the primary supplier of an active part cannot be archived, in the database too');
INSERT INTO procurement.supplier_contact (supplier_id, full_name, email, phone)
SELECT id, 'T03 Contact', 't03.contact@supplier.example', '+370 600 00000' FROM procurement.supplier WHERE code = 'T03-SUP';
SELECT procurement.anonymise_supplier_contact((SELECT max(id) FROM procurement.supplier_contact));
SELECT pg_temp.ok((SELECT full_name = 'Anonymised Contact' AND email IS NULL AND phone IS NULL AND anonymised_at IS NOT NULL
                   FROM procurement.supplier_contact WHERE id = (SELECT max(id) FROM procurement.supplier_contact)),
                  'ADR 0030: anonymising a supplier contact erases its personal data and keeps the row');
SELECT pg_temp.expect_error(
    (SELECT anonymised_at IS NOT NULL FROM procurement.supplier_contact WHERE id = (SELECT max(id) FROM procurement.supplier_contact)),$$UPDATE procurement.supplier_contact SET full_name = 'Back again' WHERE id = (SELECT max(id) FROM procurement.supplier_contact)$$,
                            'SS503', 'ADR 0030: an anonymised supplier contact is never changed again');
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.supplier_contact),$$SELECT procurement.anonymise_supplier_contact((SELECT max(id) FROM procurement.supplier_contact))$$,
                            'SS301', 'ADR 0030: anonymising a supplier contact needs Procurement.Supplier.Edit');
RESET ROLE;
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM audit.audit_log a WHERE a.table_name = 'procurement.supplier_contact'
                              AND (a.new_values ?| ARRAY['full_name', 'email', 'phone'] OR a.old_values ?| ARRAY['full_name', 'email', 'phone'])),
                  'ADR 0030: the audit trail never holds a supplier contact''s personal data');
SET LOCAL ROLE smartspare_api;

-- Security fix (STAGE_7_PLAN 12.1): app_read (reporting) reads no personal data in the module copies or the supplier
-- contacts, only masked through a view, as for employees.
SELECT pg_temp.act_as('admin.smartspare');
INSERT INTO procurement.supplier_contact (supplier_id, full_name, email, phone)
SELECT id, 'Tina Contact', 'tina.contact@supplier.example', '+370 600 00042' FROM procurement.supplier WHERE code = 'T03-SUP';
SET LOCAL ROLE smartspare_reporting;
SELECT pg_temp.expect_denied(format($$SELECT display_name FROM %s LIMIT 1$$, t), format('app_read: cannot read the employee''s display name in %s', t))
FROM unnest(ARRAY['inventory.employee_snapshot', 'procurement.employee_snapshot', 'fleet.employee_snapshot']) AS t;
SELECT pg_temp.expect_denied($$SELECT full_name, email, phone FROM procurement.supplier_contact LIMIT 1$$, 'app_read: cannot read a supplier contact''s personal data');
SELECT pg_temp.ok((SELECT full_name_masked = 'T. C.' AND email_masked IS NULL AND phone_masked IS NULL
                   FROM procurement.v_supplier_contact_masked WHERE id = (SELECT max(c.id) FROM procurement.v_supplier_contact_masked c)),
                  'app_read: supplier contacts masked (name, e-mail, phone)');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT set_config('app.user_permissions', 'Procurement.Supplier.View,Procurement.Supplier.Edit', false);
SELECT pg_temp.expect_error(
    pg_temp.holds('Procurement.Supplier.Edit') AND NOT pg_temp.holds('Procurement.Supplier.ViewPersonalData') AND EXISTS (SELECT 1 FROM procurement.supplier_contact),$$UPDATE procurement.supplier_contact SET note = 'T03' WHERE id = (SELECT max(id) FROM procurement.supplier_contact)$$, 'SS301',
                            'Plan 14.7: changing a supplier contact needs Procurement.Supplier.ViewPersonalData too, in the database');

-- PR 7l1b (STAGE_7_PLAN 14.5): a customer's name is personal data; the database refuses what the API refuses.
-- CUST-000003 is the private farmer "Petras Kazlauskas" of T001. The reporting login sets no session user.
SELECT set_config('app.user_id', '', false), set_config('app.user_permissions', '', false);
SET LOCAL ROLE smartspare_reporting;
SELECT pg_temp.expect_denied($$SELECT name FROM fleet.customer LIMIT 1$$, 'Plan 14.5: app_read cannot read a customer''s name');
SELECT pg_temp.ok((SELECT name = 'CUST-000003 · P. K.' AND name_masked FROM fleet.v_customer WHERE customer_code = 'CUST-000003'),
                  'Plan 14.7: fleet.v_customer masks a private farmer to code and initials for a session without Fleet.Customer.ViewPersonalData');
SELECT pg_temp.ok((SELECT name = 'Derlingas Laukas 1 ŽŪB' AND NOT name_masked FROM fleet.v_customer WHERE customer_code = 'CUST-000001'),
                  'Plan 14.7: a company''s name is not personal data and is not masked');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('mantas.petrauskas');
SELECT pg_temp.ok((SELECT name = 'Petras Kazlauskas' AND NOT name_masked FROM fleet.v_customer WHERE customer_code = 'CUST-000003'),
                  'Plan 14.5: a service engineer sees the name unmasked');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Fleet.Customer.Anonymise') AND EXISTS (SELECT 1 FROM fleet.customer WHERE customer_code = 'CUST-000003' AND anonymised_at IS NULL),$$SELECT fleet.anonymise_customer((SELECT id FROM fleet.customer WHERE customer_code = 'CUST-000003'))$$, 'SS301',
                            'Plan 14.5: anonymising a customer needs Fleet.Customer.Anonymise');
SELECT set_config('app.user_permissions', 'Fleet.Customer.View,Fleet.Customer.Edit', false);
SELECT pg_temp.expect_error(
    pg_temp.holds('Fleet.Customer.Edit') AND NOT pg_temp.holds('Fleet.Customer.ViewPersonalData') AND EXISTS (SELECT 1 FROM fleet.customer WHERE customer_code = 'CUST-000003'),$$UPDATE fleet.customer SET farm_size_ha = farm_size_ha WHERE customer_code = 'CUST-000003'$$, 'SS301',
                            'Plan 14.5: changing a customer needs Fleet.Customer.ViewPersonalData too, so a masked name is never written back');
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_denied($$UPDATE fleet.customer SET customer_code = 'CUST-999999' WHERE customer_code = 'CUST-000003'$$, 'PR 7l1b: the customer code never changes, for administrators too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.machine m JOIN fleet.customer c ON c.id = m.customer_id WHERE m.status = 'active' AND NOT c.is_archived),
    $$UPDATE fleet.customer SET is_archived = true, archived_at = now() WHERE id = (SELECT customer_id FROM fleet.machine WHERE status = 'active' LIMIT 1)$$,
    'SS501', 'machine(s) in service', 'PR 7l1b: a customer with machines in service cannot be archived, in the database too');
RESET ROLE;
INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
VALUES (-7303, 'T03A', 'T03 archived hub', false, true, now());
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.customer WHERE customer_code = 'CUST-000003') AND (SELECT is_archived FROM fleet.warehouse_snapshot WHERE warehouse_id = -7303),$$UPDATE fleet.customer SET region_warehouse_id = -7303 WHERE customer_code = 'CUST-000003'$$, 'SS500',
                            'ADR 0029: a customer cannot move to an archived regional hub');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.customer WHERE customer_code = 'CUST-000001' AND anonymised_at IS NULL) AND pg_temp.holds('Fleet.Customer.Anonymise'),$$SELECT fleet.anonymise_customer((SELECT id FROM fleet.customer WHERE customer_code = 'CUST-000001'))$$, 'SS504',
                            'Plan section 6: only a private farmer is anonymised; a company''s name is not personal data');
SELECT fleet.anonymise_customer((SELECT id FROM fleet.customer WHERE customer_code = 'CUST-000003'));
SELECT pg_temp.ok((SELECT name = 'Anonymised Customer' AND erp_ref_hash IS NULL AND anonymised_at IS NOT NULL
                   FROM fleet.customer WHERE customer_code = 'CUST-000003'),
                  'Plan 14.5: anonymising a customer erases the name and the ERP reference and keeps the row');
SELECT pg_temp.expect_error(
    (SELECT anonymised_at IS NOT NULL FROM fleet.customer WHERE customer_code = 'CUST-000003'),$$UPDATE fleet.customer SET name = 'Back again' WHERE customer_code = 'CUST-000003'$$, 'SS503',
                            'Plan 14.5: an anonymised customer is never changed again');
RESET ROLE;
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM audit.audit_log a WHERE a.table_name = 'fleet.customer'
                              AND (a.new_values ?| ARRAY['name', 'erp_ref_hash'] OR a.old_values ?| ARRAY['name', 'erp_ref_hash'])),
                  'Plan 14.5: the audit trail never holds a customer''s name or ERP reference');
SET LOCAL ROLE smartspare_api;

-- PR 7l2a: machine models keep the API's rules in the database.
RESET ROLE;
INSERT INTO fleet.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at) VALUES (-7304, 'T03B', 'T03 archived brand', true, now());
INSERT INTO fleet.machine_model (brand_id, machine_type_id, model_name) SELECT b.id, (SELECT min(id) FROM ref.machine_type), 'Axion T03'
FROM catalog.brand b WHERE b.code = 'CLAAS';
SELECT pg_temp.ok((SELECT code = 'CLAAS-AXION-T03' FROM fleet.machine_model WHERE model_name = 'Axion T03'),
                  'PR 7l2a: a SQL writer that gives no code gets one from the brand and the model name');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.machine_model WHERE model_name = 'Axion T03') AND (SELECT is_archived FROM fleet.brand_snapshot WHERE brand_id = -7304),$$UPDATE fleet.machine_model SET brand_id = -7304 WHERE model_name = 'Axion T03'$$, 'SS500',
                            'PR 7l2a: an archived brand cannot be chosen for a machine model, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.machine m JOIN fleet.machine_model mm ON mm.id = m.model_id WHERE m.status <> 'decommissioned' AND NOT mm.is_archived),
    $$UPDATE fleet.machine_model SET is_archived = true, archived_at = now()
      WHERE id = (SELECT model_id FROM fleet.machine WHERE status <> 'decommissioned' LIMIT 1)$$,
    'SS501', 'machine(s) in use', 'PR 7l2a: a machine model that machines use cannot be archived, in the database too');

-- PR 7l2b (ADR 0025 amendment): archived = decommissioned; an inactive machine behaves as an active one.
RESET ROLE;
CREATE TEMP TABLE t03_machine ON COMMIT DROP AS
SELECT m.id FROM fleet.machine m
WHERE m.status = 'active' AND NOT EXISTS (SELECT 1 FROM fleet.service_order so WHERE so.machine_id = m.id AND so.status IN ('draft', 'parts_reserved', 'in_progress'))
ORDER BY m.id LIMIT 1;
GRANT SELECT ON t03_machine TO PUBLIC;
UPDATE fleet.machine SET status = 'inactive' WHERE id = (SELECT id FROM t03_machine);
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.ok((SELECT m.name = mm.model_name || ' (' || m.manufacture_year || ')' FROM fleet.machine m JOIN fleet.machine_model mm ON mm.id = m.model_id
                   WHERE m.id = (SELECT id FROM t03_machine)),
                  'PR 7l2b: a machine''s name is its model and year');
SELECT pg_temp.act_as('mantas.petrauskas');
SELECT pg_temp.ok((SELECT count(*) >= 0 FROM fleet.log_engine_hours((SELECT id FROM t03_machine),
                      (SELECT current_engine_hours FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)), now(), 'manual')),
                  'ADR 0025 amendment: an inactive machine accepts an engine-hours reading');
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_denied($$UPDATE fleet.machine SET vin = 'T03VIN0000001' WHERE id = (SELECT id FROM t03_machine)$$, 'PR 7l2b: the VIN never changes, for administrators too');
RESET ROLE;
INSERT INTO fleet.customer (customer_code, region_warehouse_id, name, is_archived, archived_at)
SELECT 'CUST-999303', min(id), 'T03 archived customer', true, now() FROM inventory.warehouse;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.expect_error(
    (SELECT status <> 'decommissioned' FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)) AND (SELECT is_archived FROM fleet.customer WHERE customer_code = 'CUST-999303'),$$UPDATE fleet.machine SET customer_id = (SELECT id FROM fleet.customer WHERE customer_code = 'CUST-999303')
                              WHERE id = (SELECT id FROM t03_machine)$$, 'SS500',
                            'PR 7l2b: an archived customer cannot be chosen for a machine, in the database too');
UPDATE fleet.machine SET is_archived = true, archived_at = now() WHERE id = (SELECT id FROM t03_machine);
SELECT pg_temp.ok((SELECT status = 'decommissioned' FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)),
                  'ADR 0025 amendment: archiving a machine decommissions it');
SELECT pg_temp.act_as('mantas.petrauskas');
SELECT pg_temp.expect_error(
    (SELECT status = 'decommissioned' FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)),$$SELECT * FROM fleet.log_engine_hours((SELECT id FROM t03_machine), 999999, now(), 'manual')$$, 'SS102',
                            'ADR 0025 amendment: a decommissioned machine takes no reading');
SELECT pg_temp.act_as('admin.smartspare');
UPDATE fleet.machine SET is_archived = false, archived_at = NULL, archived_by = NULL WHERE id = (SELECT id FROM t03_machine);
SELECT pg_temp.ok((SELECT status = 'active' FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)),
                  'ADR 0025 amendment: restoring a machine makes it active');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id WHERE so.status IN ('draft', 'parts_reserved', 'in_progress') AND NOT m.is_archived),
    $$UPDATE fleet.machine SET is_archived = true, archived_at = now()
      WHERE id = (SELECT machine_id FROM fleet.service_order WHERE status IN ('draft', 'parts_reserved', 'in_progress') LIMIT 1)$$,
    'SS501', 'open service order', 'ADR 0025 amendment: a machine with open service orders cannot be decommissioned, in the database too');

-- PR 7m1: service works keep the API's rules in the database.
RESET ROLE;
INSERT INTO fleet.machine_model (brand_id, machine_type_id, model_name, is_archived, archived_at)
SELECT b.id, (SELECT min(id) FROM ref.machine_type), 'Axion T03 old', true, now() FROM catalog.brand b WHERE b.code = 'CLAAS';
INSERT INTO fleet.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
VALUES (-7305, 'CLAAS', 'T03-INACTIVE', 'T03 inactive part', 'PCS', false, now());
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
INSERT INTO fleet.service_work (code, name, norm_hours, model_id) SELECT 'T03-WORK', 'T03 work', 1.00, id FROM fleet.machine_model WHERE model_name = 'Axion T03';
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.service_work WHERE code = 'T03-WORK') AND (SELECT is_archived FROM fleet.machine_model WHERE model_name = 'Axion T03 old'),$$UPDATE fleet.service_work SET model_id = (SELECT id FROM fleet.machine_model WHERE model_name = 'Axion T03 old') WHERE code = 'T03-WORK'$$,
                            'SS500', 'PR 7m1: an archived machine model cannot be chosen for a service work, in the database too');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.service_work WHERE code = 'T03-WORK') AND (SELECT is_archived FROM fleet.brand_snapshot WHERE brand_id = -7304),$$UPDATE fleet.service_work SET model_id = NULL, brand_id = -7304 WHERE code = 'T03-WORK'$$,
                            'SS500', 'PR 7m1: an archived brand cannot be chosen for a service work, in the database too');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.service_work WHERE code = 'T03-WORK') AND (SELECT NOT is_active FROM fleet.part_snapshot WHERE part_id = -7305),$$INSERT INTO fleet.service_work_part (service_work_id, part_id, quantity) SELECT id, -7305, 1 FROM fleet.service_work WHERE code = 'T03-WORK'$$,
                            'SS500', 'PR 7m1: an inactive part cannot join a standard kit, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.service_work w JOIN fleet.machine_model mm ON mm.id = w.model_id WHERE mm.model_name = 'Axion T03' AND NOT w.is_archived AND NOT mm.is_archived),
    $$UPDATE fleet.machine_model SET is_archived = true, archived_at = now() WHERE model_name = 'Axion T03'$$,
    'SS501', 'active service work', 'PR 7m1: a machine model with active service works cannot be archived, in the database too');
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Fleet.ServiceWork.Edit') AND EXISTS (SELECT 1 FROM fleet.service_work_part),$$UPDATE fleet.service_work_part SET quantity = quantity WHERE ctid = (SELECT ctid FROM fleet.service_work_part LIMIT 1)$$, 'SS301',
                            'PR 7m1: a change to a standard kit needs Fleet.ServiceWork.Edit in the database');

-- PR 7m2: plans and orders carry service works; the plan kit is a view over the works' kits.
RESET ROLE;
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM fleet.maintenance_plan p
                              WHERE NOT EXISTS (SELECT 1 FROM fleet.maintenance_plan_work pw JOIN fleet.service_work w ON w.id = pw.service_work_id
                                                WHERE pw.maintenance_plan_id = p.id AND w.code = 'PLAN-' || p.id)),
                  'PR 7m2: every maintenance plan has its own service work, whose kit is the plan kit');
SELECT pg_temp.ok((SELECT bool_and(w.norm_hours = 2.50 AND NOT w.norm_hours_review)
                   FROM fleet.maintenance_plan p JOIN fleet.service_work w ON w.code = 'PLAN-' || p.id WHERE p.name = 'Engine service'),
                  'PR 7m2: a plan of a known kind gets the demo data''s norm hours, not marked for review');
INSERT INTO fleet.maintenance_plan (model_id, interval_hours, name)
SELECT id, 9990, 'T03 inspection' FROM fleet.machine_model WHERE model_name = 'Axion T03';
INSERT INTO fleet.maintenance_plan_part (maintenance_plan_id, part_id, quantity)
SELECT p.id, (SELECT min(part_id) FROM fleet.part_snapshot WHERE is_active), 2 FROM fleet.maintenance_plan p WHERE p.name = 'T03 inspection';
SELECT pg_temp.ok((SELECT w.norm_hours_review AND k.quantity = 2
                   FROM fleet.maintenance_plan p JOIN fleet.service_work w ON w.code = 'PLAN-' || p.id
                   JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = p.id
                   WHERE p.name = 'T03 inspection'),
                  'Owner decision (30 Nov): a plan kit of an unknown kind becomes a work marked "norm hours need review", and the view shows the kit');
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM fleet.service_order so
                              WHERE so.maintenance_plan_id IS NOT NULL
                                AND NOT EXISTS (SELECT 1 FROM fleet.service_order_work ow WHERE ow.service_order_id = so.id)),
                  'PR 7m2: every service order of a plan carries the plan''s works');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.maintenance_plan_work pw JOIN fleet.maintenance_plan p ON p.id = pw.maintenance_plan_id JOIN fleet.service_work w ON w.id = pw.service_work_id WHERE p.is_active AND NOT w.is_archived),
    $$UPDATE fleet.service_work SET is_archived = true, archived_at = now()
      WHERE id = (SELECT pw.service_work_id FROM fleet.maintenance_plan_work pw JOIN fleet.maintenance_plan p ON p.id = pw.maintenance_plan_id
                  WHERE p.is_active LIMIT 1)$$,
    'SS501', 'active maintenance plan', 'PR 7m2: a service work that active plans use cannot be archived, in the database too');
SELECT pg_temp.expect_denied($$INSERT INTO fleet.maintenance_plan_part (maintenance_plan_id, part_id, quantity) VALUES (1, 1, 1)$$, 'PR 7m2: plans stay reference data; the API login cannot write the plan kit view');

-- PR 7m3a: a repair's works keep the API's rules in the database (RepairWorks).
RESET ROLE;
CREATE TEMP TABLE t03_order ON COMMIT DROP AS
SELECT so.id, mm.brand_id FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id JOIN fleet.machine_model mm ON mm.id = m.model_id
WHERE so.status = 'draft' ORDER BY so.id LIMIT 1;
GRANT SELECT ON t03_order TO PUBLIC;
INSERT INTO fleet.service_work (code, name, norm_hours, is_archived, archived_at) VALUES ('T03-ARCH', 'T03 archived work', 1.00, true, now());
INSERT INTO fleet.service_work (code, name, norm_hours, brand_id)
SELECT 'T03-FOREIGN', 'T03 work of another brand', 1.00, min(b.id) FROM catalog.brand b WHERE b.id <> (SELECT brand_id FROM t03_order) AND NOT b.is_archived;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.service_order WHERE id = (SELECT id FROM t03_order) AND status = 'draft') AND (SELECT is_archived FROM fleet.service_work WHERE code = 'T03-ARCH'),$$INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
                              SELECT (SELECT id FROM t03_order), id, 1 FROM fleet.service_work WHERE code = 'T03-ARCH'$$,
                            'SS500', 'The service work T03-ARCH is archived and cannot be chosen.',
                            'PR 7m3a, 7n1b: an archived service work cannot join an order, in the database too, in the API''s words');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM fleet.service_order WHERE id = (SELECT id FROM t03_order) AND status = 'draft') AND (SELECT brand_id <> (SELECT brand_id FROM t03_order) AND NOT is_archived FROM fleet.service_work WHERE code = 'T03-FOREIGN'),$$INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
                              SELECT (SELECT id FROM t03_order), id, 1 FROM fleet.service_work WHERE code = 'T03-FOREIGN'$$,
                            'SS500', 'PR 7m3a: a service work for another brand than the machine''s cannot join its order, in the database too');
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Fleet.ServiceOrder.Create') AND EXISTS (SELECT 1 FROM fleet.service_order WHERE id = (SELECT id FROM t03_order)) AND EXISTS (SELECT 1 FROM fleet.service_work WHERE code = 'INSP-PRESEASON' AND NOT is_archived),$$INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
                              SELECT (SELECT id FROM t03_order), id, 1 FROM fleet.service_work WHERE code = 'INSP-PRESEASON'$$,
                            'SS301', 'PR 7m3a: recording an order''s works needs Fleet.ServiceOrder.Create in the database');

-- PR 7n1b (plan 4.1, 14.10): service orders refuse a decommissioned machine, an archived customer and an inactive part
-- in the database too, in the API's words; the drafting function and the demo data (the table owner) are exempt.
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.service_order WHERE id = (SELECT id FROM t03_order) AND status = 'draft') AND (SELECT NOT is_active FROM fleet.part_snapshot WHERE part_id = -7305),
    $$INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required) VALUES ((SELECT id FROM t03_order), -7305, 1)$$,
    'SS500', 'The part T03-INACTIVE is archived and cannot be chosen.',
    'PR 7n1b: a service-order line cannot use a part that Fleet''s copy marks inactive, in the database too');
UPDATE fleet.machine SET is_archived = true, archived_at = now() WHERE id = (SELECT id FROM t03_machine);
SELECT pg_temp.expect_error_containing(
    (SELECT status = 'decommissioned' FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)),
    $$INSERT INTO fleet.service_order (machine_id, warehouse_id) SELECT id, home_warehouse_id FROM fleet.machine WHERE id = (SELECT id FROM t03_machine)$$,
    'SS102', 'The machine is decommissioned: it takes no readings or service orders. Restore it first.',
    'PR 7n1b (12.1): a decommissioned machine gets no service order in the database either, not only in the API');
UPDATE fleet.machine SET is_archived = false, archived_at = NULL, archived_by = NULL WHERE id = (SELECT id FROM t03_machine);
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM fleet.machine m JOIN fleet.customer c ON c.id = m.customer_id WHERE m.status <> 'decommissioned' AND NOT c.is_archived),
    $$UPDATE fleet.customer SET is_archived = true, archived_at = now()
      WHERE id = (SELECT customer_id FROM fleet.machine WHERE status <> 'decommissioned' ORDER BY id LIMIT 1)$$,
    'SS501', 'machine', 'Owner decision (30 Nov, 14.10): a customer with machines in service cannot be archived, whoever writes it');
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM fleet.machine m JOIN fleet.customer c ON c.id = m.customer_id
                              WHERE c.is_archived AND m.status <> 'decommissioned'),
                  'Owner decision (30 Nov, 14.10): an archived customer has only decommissioned machines, so readings and drafts are refused through the machine');

-- PR 7o1a (plan 14.12): the approval threshold has its own permission, in the database too; Procurement's warehouse
-- copy is written only through procurement.apply_warehouses, never by an application role directly.
SELECT pg_temp.act_as('egle.stankeviciute');             -- a warehouse keeper holds no threshold permission
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.ApprovalThreshold.Edit') AND EXISTS (SELECT 1 FROM procurement.approval_threshold WHERE currency_code = 'EUR'),$$UPDATE procurement.approval_threshold SET amount = amount WHERE currency_code = 'EUR'$$, 'SS301',
                            'Owner decision (30 Nov, 14.12): changing an approval threshold needs Procurement.ApprovalThreshold.Edit in the database');
SELECT pg_temp.ok(NOT has_function_privilege('app_write', 'procurement.apply_warehouses(timestamptz, smallint[], text[], text[], boolean[])', 'EXECUTE')
                  AND NOT has_table_privilege('app_write', 'procurement.warehouse_snapshot', 'INSERT'),
                  'PR 7o1a: Procurement''s warehouse copy is read-only for the application roles; only the module''s logins apply events');

-- PR 7o1b (plan 14.12 items 4 and 8): a release is not an approval, and the author never approves, in the database too.
RESET ROLE;
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.purchase_order WHERE release_kind = 'AUTO_BELOW_THRESHOLD' AND approved_by IS NULL),
    $$UPDATE procurement.purchase_order SET approved_by = created_by, approved_at = now()
      WHERE id = (SELECT min(id) FROM procurement.purchase_order WHERE release_kind = 'AUTO_BELOW_THRESHOLD')$$,
    '23514', 'ck_purchase_order', 'Owner decision (30 Nov, 14.12): an automatic release records no approver, and the author is never one, whoever writes it');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.purchase_order WHERE release_kind = 'AUTO_BELOW_THRESHOLD' AND approved_by IS NULL),
    $$UPDATE procurement.purchase_order SET release_kind = 'APPROVED'
      WHERE id = (SELECT min(id) FROM procurement.purchase_order WHERE release_kind = 'AUTO_BELOW_THRESHOLD')$$,
    '23514', 'ck_purchase_order_release_approved', 'Owner decision (30 Nov, 14.12): a release by approval requires an approver');
INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days, currency_code, is_archived, archived_at)
VALUES ('T03-ARCH-SUP', 'T03 archived supplier for purchase orders', 'DE', 10, 'EUR', true, now());
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'T03-ARCH-SUP' AND is_archived),
    $$INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by, currency_code)
      SELECT s.id, (SELECT min(id) FROM inventory.warehouse), util.current_app_user(), 'EUR' FROM procurement.supplier s WHERE s.code = 'T03-ARCH-SUP'$$,
    'SS500', 'The supplier T03-ARCH-SUP is archived and cannot be chosen.', 'PR 7o1b: a new purchase order refuses an archived supplier, in the database too');

-- #53 (STAGE_7_PLAN 12.1, the fourth "API checked, database did not"): brand-scoped actions check the brands of every
-- line in the database too. Rasa manages JD and VAD, Tomas CLAAS; a proposed transfer of a CLAAS part, prepared as the owner.
RESET ROLE;
INSERT INTO inventory.transfer_order (number, from_warehouse_id, to_warehouse_id)
SELECT 'TR-2099-990053', f.id, t.id FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'PNV';
INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity)
SELECT o.id, (SELECT min(p.id) FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id WHERE b.code = 'CLAAS' AND NOT p.is_archived), 1
FROM inventory.transfer_order o WHERE o.number = 'TR-2099-990053';
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('rasa.kazlauskiene');
SELECT pg_temp.expect_error_containing(
    pg_temp.holds('Inventory.Transfer.Approve') AND NOT pg_temp.holds('Inventory.Transfer.ApproveAnyBrand') AND (SELECT status = 'proposed' FROM inventory.transfer_order WHERE number = 'TR-2099-990053'),$$SELECT inventory.approve_transfer((SELECT id FROM inventory.transfer_order WHERE number = 'TR-2099-990053'))$$,
    'SS301', 'Every part of the transfer must belong to one of your brands.', '#53: a brand manager cannot approve a transfer of another brand in the database either');
SELECT pg_temp.expect_error_containing(
    pg_temp.holds('Inventory.Transfer.Cancel') AND NOT pg_temp.holds('Inventory.Transfer.CancelAnyBrand') AND (SELECT status = 'proposed' FROM inventory.transfer_order WHERE number = 'TR-2099-990053'),$$SELECT inventory.cancel_transfer((SELECT id FROM inventory.transfer_order WHERE number = 'TR-2099-990053'), 'T03')$$,
    'SS301', 'Every part of the transfer must belong to one of your brands.', '#53: a brand manager cannot cancel a transfer of another brand in the database either');
-- An open order with a CLAAS line (from Procurement's part copy); the guard keeps the next assertions from passing on a
-- missing order, as they did before PR 7o2 (an empty brand set is refused before the order is looked up).
CREATE TEMP TABLE t03_claas_po AS
SELECT min(po.id) AS id FROM procurement.purchase_order po
JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
JOIN procurement.part_snapshot p ON p.part_id = l.part_id
WHERE p.brand_code = 'CLAAS' AND po.status IN ('pending_approval', 'approved');
SELECT pg_temp.ok((SELECT id IS NOT NULL FROM t03_claas_po), '#53: the demo data has an open purchase order with a CLAAS line');
SELECT pg_temp.expect_error_containing(
    pg_temp.holds('Procurement.PurchaseOrder.Cancel') AND NOT pg_temp.holds('Procurement.PurchaseOrder.CancelAnyBrand') AND (SELECT id IS NOT NULL FROM t03_claas_po),
    $$SELECT procurement.cancel_purchase_order((SELECT id FROM t03_claas_po), 'T03')$$,
    'SS301', 'Every part of the purchase order must belong to one of your brands.', '#53: a brand manager cannot cancel a purchase order of another brand in the database either');
SELECT pg_temp.expect_error_containing(
    pg_temp.holds('Procurement.PurchaseOrder.Approve') AND NOT pg_temp.holds('Procurement.PurchaseOrder.ApproveAnyBrand') AND (SELECT id IS NOT NULL FROM t03_claas_po),
    $$SELECT procurement.return_purchase_order_to_draft((SELECT id FROM t03_claas_po), 'T03')$$,
    'SS301', 'Every part of the purchase order must belong to one of your brands.', 'PR 7o2: returning a purchase order to draft is brand-scoped in the database');
SELECT pg_temp.act_as('tomas.radzevicius');
SELECT inventory.cancel_transfer((SELECT id FROM inventory.transfer_order WHERE number = 'TR-2099-990053'), 'T03: in scope');
SELECT pg_temp.ok((SELECT status = 'cancelled' FROM inventory.transfer_order WHERE number = 'TR-2099-990053'),
                  '#53: the manager of the brand cancels the same transfer');

-- PR 8i (#14, STAGE_8_PLAN 6): deciding a recommendation is brand-scoped in the database too
-- (forecast.record_recommendation_decision, the part's brand from Forecasting's part copy). Two open recommendations of a
-- CLAAS part, prepared as the owner.
RESET ROLE;
CREATE TEMP TABLE t03_claas_rec (id bigint);
WITH part AS (SELECT min(part_id) AS part_id FROM forecast.part_snapshot WHERE brand_code = 'CLAAS' AND brand_id IS NOT NULL),
     ins AS (
    INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, base_demand_qty, maintenance_demand_qty,
        lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
    SELECT (SELECT max(id) FROM forecast.forecast_run), 'transfer', t.id, part.part_id, f.id, 1, 0, 0, 0, 0, 0, -1, 1, 1
    FROM part, inventory.warehouse f, inventory.warehouse t, generate_series(1, 2) g WHERE f.code = 'KLP' AND t.code = 'PNV'
    ORDER BY g
    RETURNING id)
INSERT INTO t03_claas_rec SELECT id FROM ins ORDER BY id;
GRANT SELECT ON t03_claas_rec TO PUBLIC;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Forecasting.Recommendation.Decide') AND (SELECT count(*) = 2 FROM t03_claas_rec),
    $$SELECT forecast.record_recommendation_decision((SELECT min(id) FROM t03_claas_rec), 'reject', NULL, 'T03')$$,
    'SS301', '#14: deciding a recommendation needs Forecasting.Recommendation.Decide, in the database too');
SELECT pg_temp.act_as('rasa.kazlauskiene');
SELECT pg_temp.expect_error_containing(
    pg_temp.holds('Forecasting.Recommendation.Decide') AND NOT pg_temp.holds('Forecasting.Recommendation.DecideAnyBrand')
        AND (SELECT bool_and(r.status = 'open') FROM forecast.recommendation r WHERE r.id IN (SELECT id FROM t03_claas_rec)),
    $$SELECT forecast.record_recommendation_decision((SELECT min(id) FROM t03_claas_rec), 'reject', NULL, 'T03')$$,
    'SS301', 'Every part of the recommendation must belong to one of your brands.', '#14: a brand manager cannot decide a recommendation of another brand in the database either');
SELECT pg_temp.act_as('tomas.radzevicius');
SELECT forecast.record_recommendation_decision((SELECT min(id) FROM t03_claas_rec), 'reject', NULL, 'T03: in scope');
SELECT pg_temp.ok((SELECT status = 'rejected' FROM forecast.recommendation WHERE id = (SELECT min(id) FROM t03_claas_rec)),
                  '#14: the manager of the part''s brand decides the recommendation');
SELECT pg_temp.act_as('ignas.zukauskas');               -- a planner decides for any brand (DecideAnyBrand)
SELECT forecast.record_recommendation_decision((SELECT max(id) FROM t03_claas_rec), 'reject', NULL, 'T03: any brand');
SELECT pg_temp.ok(pg_temp.holds('Forecasting.Recommendation.DecideAnyBrand')
                  AND (SELECT status = 'rejected' FROM forecast.recommendation WHERE id = (SELECT max(id) FROM t03_claas_rec)),
                  '#14: Forecasting.Recommendation.DecideAnyBrand decides a recommendation of any brand');

-- #657: purchases accepted in batches. The database refuses what a batch must not accept, whatever the API checked; a call
-- with four arguments (the service version deployed before the migration) still works and is an individual decision.
RESET ROLE;
CREATE TEMP TABLE t03_batch_rec (id bigint, tag text);
WITH part AS (SELECT min(part_id) AS part_id FROM forecast.part_snapshot WHERE brand_code = 'CLAAS' AND brand_id IS NOT NULL),
     wanted (n, tag, kind, no_supplier, cost) AS (VALUES (1, 'single', 'purchase', false, 10), (2, 'batch', 'purchase', false, 10), (3, 'transfer', 'transfer', false, 10),
                                                         (4, 'no price', 'purchase', false, NULL), (5, 'no supplier', 'purchase', true, NULL), (6, 'open', 'purchase', false, 10)),
     ins AS (
    INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id, supplier_id, no_supplier, base_demand_qty, maintenance_demand_qty,
        lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty, net_position_qty, recommended_qty, estimated_cost_eur)
    SELECT (SELECT max(id) FROM forecast.forecast_run), w.kind::forecast.recommendation_kind, t.id, part.part_id, CASE WHEN w.kind = 'transfer' THEN f.id END,
           CASE WHEN w.kind = 'purchase' AND NOT w.no_supplier THEN (SELECT min(id) FROM procurement.supplier) END, w.no_supplier, 1, 0, 0, 0, 0, 0, -1, w.n, w.cost
    FROM wanted w, part, inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'PNV'
    ORDER BY w.n
    RETURNING id, recommended_qty)
INSERT INTO t03_batch_rec SELECT ins.id, w.tag FROM ins JOIN wanted w ON w.n = ins.recommended_qty ORDER BY ins.id;
GRANT SELECT ON t03_batch_rec TO PUBLIC;
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('rasa.kazlauskiene');
SELECT pg_temp.expect_error(
    pg_temp.holds('Forecasting.Recommendation.Decide') AND NOT pg_temp.holds('Forecasting.Recommendation.DecideAnyBrand')
        AND (SELECT r.status = 'open' FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'batch'),
    $$SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'batch'), 'accept', NULL, NULL, true)$$,
    'SS301', '#657: a batch is brand-scoped in the database too');
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'single'), 'accept', NULL, NULL);
SELECT pg_temp.ok((SELECT r.status = 'accepted' AND NOT r.decided_in_batch FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'single'),
                  '#657: a decision with four arguments still works and is an individual one');
SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'batch'), 'accept', NULL, NULL, true);
SELECT pg_temp.ok((SELECT r.status = 'accepted' AND r.decided_in_batch AND r.final_qty = r.recommended_qty FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'batch'),
                  '#657: a purchase accepted in a batch is marked so');
SELECT pg_temp.expect_error_containing(
    (SELECT r.status = 'open' AND r.kind = 'transfer' FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'transfer'),
    $$SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'transfer'), 'accept', NULL, NULL, true)$$,
    'SS300', 'Only purchases can be accepted in a batch', '#657: a transfer is not accepted in a batch, in the database too');
SELECT pg_temp.expect_error_containing(
    (SELECT r.status = 'open' AND r.estimated_cost_eur IS NULL AND NOT r.no_supplier FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'no price'),
    $$SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'no price'), 'accept', NULL, NULL, true)$$,
    'SS300', 'no known price in EUR', '#657: a purchase without a EUR price is not accepted in a batch, in the database too');
SELECT pg_temp.expect_error_containing(
    (SELECT r.status = 'open' AND r.no_supplier FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'no supplier'),
    $$SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'no supplier'), 'accept', NULL, NULL, true)$$,
    'SS300', 'no primary supplier', '#657: a purchase without a supplier is not accepted in a batch, in the database too');
SELECT pg_temp.expect_error(
    (SELECT r.status = 'open' FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'open'),
    $$SELECT forecast.record_recommendation_decision((SELECT id FROM t03_batch_rec WHERE tag = 'open'), 'reject', NULL, 'T03', true)$$,
    '22023', '#657: a batch only accepts; it never rejects or overrides');
RESET ROLE;
SELECT pg_temp.ok((SELECT m.batch_accepted >= 1 AND m.individual_decided >= 1
                          AND m.batch_accepted + m.individual_decided = (SELECT count(*) FROM forecast.recommendation WHERE decided_at IS NOT NULL)
                   FROM mart.v_kpi_decision_modes m),
                  '#657: KPI-04''s two modes add up to every decision');
SELECT pg_temp.expect_error(
    (SELECT r.status = 'open' FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'open'),
    $$UPDATE forecast.recommendation SET decided_in_batch = true WHERE id = (SELECT id FROM t03_batch_rec WHERE tag = 'open')$$,
    '23514', '#657: only an accepted purchase can carry the mark of a batch');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT forecast.reopen_recommendation((SELECT id FROM t03_batch_rec WHERE tag = 'batch'), 'T03: refused by Procurement');
SELECT pg_temp.ok((SELECT r.status = 'open' AND NOT r.decided_in_batch FROM forecast.recommendation r JOIN t03_batch_rec b ON b.id = r.id WHERE b.tag = 'batch'),
                  '#657: a reopened recommendation loses the mark together with the decision');

-- PR 7n1a (plan 4.1, 14.9): transfers and stock adjustments refuse archived references in the database too, with the
-- API's sentence (util.raise_archived_reference). Prepared as the owner: an archived hub, part and adjustment reason.
RESET ROLE;
INSERT INTO inventory.warehouse (code, name, city, is_archived, archived_at) VALUES ('TARC', 'T03 archived hub', 'Test', true, now());
INSERT INTO catalog.part (brand_id, oem_part_number, description, category_id, uom_id, unit_cost, is_archived, archived_at)
SELECT b.id, 'T03-ARCHIVED-1', 'Archived part', c.id, u.id, 1, true, now()
FROM catalog.brand b, ref.part_category c, ref.unit_of_measure u WHERE b.code = 'JD' AND c.code = 'OIL_FILTER' AND u.code = 'PCS';
INSERT INTO inventory.adjustment_reason (code, name, direction, requires_note, is_archived, archived_at)
VALUES ('T03_ARCHIVED', 'T03 archived reason', 'BOTH', false, true, now());
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'TARC' AND is_archived) AND EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'KLP' AND NOT is_archived),
    $$INSERT INTO inventory.transfer_order (number, from_warehouse_id, to_warehouse_id)
      SELECT 'TR-2099-990002', f.id, t.id FROM inventory.warehouse f, inventory.warehouse t WHERE f.code = 'KLP' AND t.code = 'TARC'$$,
    'SS500', 'The warehouse TARC is archived and cannot be chosen.', 'PR 7n1a: a new transfer cannot use an archived hub, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM inventory.transfer_order WHERE number = 'TR-2099-990001') AND EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'T03-ARCHIVED-1' AND is_archived),
    $$INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity)
      SELECT o.id, p.id, 1 FROM inventory.transfer_order o, catalog.part p WHERE o.number = 'TR-2099-990001' AND p.oem_part_number = 'T03-ARCHIVED-1'$$,
    'SS500', 'The part T03-ARCHIVED-1 is archived and cannot be chosen.', 'PR 7n1a: a transfer line cannot use an archived part, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'TARC' AND is_archived) AND EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'FOUND' AND NOT is_archived),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
      SELECT now(), w.id, (SELECT min(part_id) FROM inventory.stock_balance), 'ADJUSTMENT_IN', 1, r.id, 'T03'
      FROM inventory.warehouse w, inventory.adjustment_reason r WHERE w.code = 'TARC' AND r.code = 'FOUND'$$,
    'SS500', 'The warehouse TARC is archived and cannot be chosen.', 'PR 7n1a: a stock adjustment cannot use an archived hub, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM catalog.part WHERE oem_part_number = 'T03-ARCHIVED-1' AND is_archived) AND EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'FOUND' AND NOT is_archived),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
      SELECT now(), w.id, p.id, 'ADJUSTMENT_IN', 1, r.id, 'T03'
      FROM inventory.warehouse w, catalog.part p, inventory.adjustment_reason r
      WHERE w.code = 'KLP' AND p.oem_part_number = 'T03-ARCHIVED-1' AND r.code = 'FOUND'$$,
    'SS500', 'The part T03-ARCHIVED-1 is archived and cannot be chosen.', 'PR 7n1a: a stock adjustment cannot use an archived part, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'T03_ARCHIVED' AND is_archived) AND EXISTS (SELECT 1 FROM inventory.stock_balance),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
      SELECT now(), b.warehouse_id, b.part_id, 'ADJUSTMENT_IN', 1, r.id, 'T03'
      FROM inventory.stock_balance b, inventory.adjustment_reason r WHERE r.code = 'T03_ARCHIVED' ORDER BY b.part_id, b.warehouse_id LIMIT 1$$,
    'SS500', 'The adjustment reason T03_ARCHIVED is archived and cannot be chosen.',
    'PR 7n1a: a stock adjustment cannot use an archived reason, in the database too');
SELECT pg_temp.ok((SELECT count(*) FROM pg_trigger WHERE NOT tgisinternal AND tgname IN
                   ('trg_transfer_order_warehouses_active', 'trg_transfer_line_part_active')
                   AND pg_get_triggerdef(oid) ~ 'UPDATE OF') = 2,
                  'Owner decision (30 Nov, 14.9): the transfer triggers check a reference only when a write inserts or changes it');

-- #232: every catalogue write is checked in the database too (util.trg_require_write_permission), whoever bypasses the
-- endpoint. A warehouse keeper holds none of these permissions; each statement touches one real row.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    pg_temp.has_rows(t),format($$UPDATE %s SET updated_at = updated_at WHERE ctid = (SELECT ctid FROM %s LIMIT 1)$$, t, t), 'SS301',
                            format('#232: a write to %s needs its catalogue permission in the database', t))
FROM unnest(ARRAY['inventory.adjustment_reason', 'catalog.brand', 'catalog.manufacturer', 'catalog.part', 'inventory.warehouse',
                  'inventory.warehouse_route', 'procurement.supplier', 'fleet.customer', 'fleet.machine_model', 'fleet.machine',
                  'fleet.service_work']) AS t;
SET LOCAL ROLE app_admin;                                -- Identity's administrative writes run as app_admin (#46)
SELECT pg_temp.expect_error(
    pg_temp.has_rows(t),format($$UPDATE %s SET updated_at = updated_at WHERE ctid = (SELECT ctid FROM %s LIMIT 1)$$, t, t), 'SS301',
                            format('#232: a write to %s needs its permission in the database', t))
FROM unnest(ARRAY['iam.position', 'iam.employee']) AS t;
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Role.Edit') AND EXISTS (SELECT 1 FROM iam.role WHERE code = 'WAREHOUSE_KEEPER'),$$UPDATE iam.role SET name = name WHERE code = 'WAREHOUSE_KEEPER'$$, 'SS301',
                            '#232: a write to iam.role needs Organisation.Role.Edit in the database');
-- STAGE_9_PLAN 8 R7: the account rules in the database. As app_admin (the API's administrative role), the keeper cannot
-- relink her own account to the administrator's employee (rights come from the employee), nor deactivate another account.
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Account.Edit') AND EXISTS (SELECT 1 FROM iam.app_user WHERE user_name = 'admin.smartspare')
    AND EXISTS (SELECT 1 FROM iam.app_user WHERE user_name = 'egle.stankeviciute'),
    $$UPDATE iam.app_user SET employee_id = (SELECT employee_id FROM iam.app_user WHERE user_name = 'admin.smartspare')
      WHERE user_name = 'egle.stankeviciute'$$,
    'SS301', 'R7: an account''s employee never changes through the application (no escalation by relinking)');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Account.Edit') AND EXISTS (SELECT 1 FROM iam.app_user WHERE user_name = 'admin.smartspare' AND is_active),
    $$UPDATE iam.app_user SET is_active = false WHERE user_name = 'admin.smartspare'$$,
    'SS301', 'R7: deactivating an account needs user administration, in the database too');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Role.Edit') AND EXISTS (SELECT 1 FROM iam.role_permission),$$DELETE FROM iam.role_permission WHERE ctid = (SELECT ctid FROM iam.role_permission LIMIT 1)$$, 'SS301',
                            '#232: changing a role''s permissions needs Organisation.Role.Edit in the database');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Position.Create') AND NOT pg_temp.holds('Organisation.Position.Edit') AND EXISTS (SELECT 1 FROM iam.position_role),$$DELETE FROM iam.position_role WHERE ctid = (SELECT ctid FROM iam.position_role LIMIT 1)$$, 'SS301',
                            '#232: changing a position''s role templates needs Organisation.Position.Create or .Edit in the database');
SET LOCAL ROLE smartspare_api;
-- R7: as the API login itself, another user's security stamp or password cannot be changed without user administration.
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Organisation.Account.Edit') AND EXISTS (SELECT 1 FROM iam.app_user WHERE user_name = 'admin.smartspare'),
    $$UPDATE iam.app_user SET security_stamp = gen_random_uuid() WHERE user_name = 'admin.smartspare'$$,
    'SS301', 'R7: another user''s security stamp or password changes only with user administration');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.supplier_contact),$$UPDATE procurement.supplier_contact SET updated_at = updated_at WHERE id = (SELECT max(id) FROM procurement.supplier_contact)$$,
                            'SS301', '#232: a write to procurement.supplier_contact needs Procurement.Supplier.Edit in the database');
SELECT set_config('app.user_id', '', false), set_config('app.user_permissions', '', false);
SELECT pg_temp.expect_error(
    current_setting('app.user_id') = '' AND cardinality(util.current_app_permissions()) = 0 AND EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'BALTIC-AP'),$$UPDATE procurement.supplier SET updated_at = updated_at WHERE code = 'BALTIC-AP'$$, 'SS301',
                            '#232: a session without an application user is refused too (no "no session user, so allowed")');
SELECT pg_temp.act_as('admin.smartspare');
WITH u AS (UPDATE catalog.brand SET updated_at = updated_at WHERE code = 'CLAAS' RETURNING 1)
SELECT pg_temp.ok((SELECT count(*) = 1 FROM u),
                  '#232: the holder of the permission writes the catalogue');
-- The guard (#232): a table with archive columns that an application role may write must carry the permission trigger,
-- so the next catalogue cannot repeat the gap. Snapshots and copies are written only by SECURITY DEFINER functions.
CREATE FUNCTION pg_temp.unchecked_catalogue_tables() RETURNS text
LANGUAGE sql STABLE AS $$
    SELECT coalesce(string_agg(c.oid::regclass::text, ', ' ORDER BY c.oid::regclass::text), '')
    FROM pg_class c
    WHERE c.relkind IN ('r', 'p')
      AND EXISTS (SELECT 1 FROM pg_attribute a WHERE a.attrelid = c.oid AND a.attname = 'is_archived' AND NOT a.attisdropped)
      AND EXISTS (SELECT 1 FROM unnest(ARRAY['app_write', 'app_admin']) r (role)
                  WHERE has_table_privilege(r.role, c.oid, 'INSERT') OR has_table_privilege(r.role, c.oid, 'DELETE')
                     OR has_any_column_privilege(r.role, c.oid, 'UPDATE'))
      AND NOT EXISTS (SELECT 1 FROM pg_trigger t WHERE t.tgrelid = c.oid AND NOT t.tgisinternal
                      AND t.tgfoid = 'util.trg_require_write_permission'::regproc)
$$;
SELECT pg_temp.ok(pg_temp.unchecked_catalogue_tables() = '',
                  '#232 guard: every catalogue table an application role may write checks the write permission in the database; unchecked: '
                  || coalesce(nullif(pg_temp.unchecked_catalogue_tables(), ''), 'none'));
RESET ROLE;
SAVEPOINT guard_self_test;
DROP TRIGGER trg_require_write_permission ON catalog.brand;
SELECT pg_temp.ok(pg_temp.unchecked_catalogue_tables() = 'catalog.brand',
                  '#232 guard self-test: a catalogue table without the permission trigger is reported');
ROLLBACK TO SAVEPOINT guard_self_test;
SET LOCAL ROLE smartspare_api;

-- PR 7k3a (ADR 0030 decisions 1 and 3): part suppliers and prices keep the API's rules in the database.
SELECT pg_temp.act_as('admin.smartspare');
INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('T03-ARC', 'T03 archived supplier', 'DE', 10);
UPDATE procurement.supplier SET is_archived = true, archived_at = now() WHERE code = 'T03-ARC';
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'T03-ARC' AND is_archived),
    $$INSERT INTO procurement.supplier_part (supplier_id, part_id, moq, pack_size, lead_time_days)
      SELECT s.id, (SELECT min(part_id) FROM procurement.supplier_part), 1, 1, 10 FROM procurement.supplier s WHERE s.code = 'T03-ARC'$$,
    'SS500', 'ADR 0030: an archived supplier offers no new part, in the database too');
RESET ROLE;
INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
VALUES (-7301, 'T03', 'T03-ARCH', 'T03 archived part', false, now());
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    (SELECT NOT is_active FROM procurement.part_snapshot WHERE part_id = -7301) AND EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'BALTIC-AP' AND NOT is_archived),
    $$INSERT INTO procurement.supplier_part (supplier_id, part_id, moq, pack_size, lead_time_days)
      SELECT id, -7301, 1, 1, 10 FROM procurement.supplier WHERE code = 'BALTIC-AP'$$,
    'SS500', 'ADR 0030: an archived part gets no new supplier, in the database too');
SELECT pg_temp.expect_error_containing(
    EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.purchase_order po ON po.supplier_id = sp.supplier_id AND po.status IN ('draft', 'pending_approval', 'approved') JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id AND l.part_id = sp.part_id WHERE NOT sp.is_archived),
    $$UPDATE procurement.supplier_part sp SET is_archived = true, archived_at = now(), is_preferred = false
      WHERE sp.id = (SELECT sp2.id FROM procurement.supplier_part sp2
                     JOIN procurement.purchase_order po ON po.supplier_id = sp2.supplier_id AND po.status IN ('draft', 'pending_approval', 'approved')
                     JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id AND l.part_id = sp2.part_id
                     ORDER BY sp2.id LIMIT 1)$$,
    'SS501', 'open purchase order(s)', 'ADR 0030: a part supplier on open purchase-order lines cannot be archived, in the database too');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_part),
    $$INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
      SELECT id, current_date - 1, 9.99, 'EUR' FROM procurement.supplier_part ORDER BY id LIMIT 1$$,
    'SS503', 'ADR 0030: a new price never starts in the past (the price of a past day never changes)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_part sp WHERE NOT sp.is_preferred AND NOT sp.is_archived AND EXISTS (SELECT 1 FROM procurement.supplier_part o WHERE o.part_id = sp.part_id AND o.is_preferred AND NOT o.is_archived)),
    $$UPDATE procurement.supplier_part SET is_preferred = true
      WHERE id = (SELECT sp.id FROM procurement.supplier_part sp
                  WHERE NOT sp.is_preferred AND NOT sp.is_archived
                    AND EXISTS (SELECT 1 FROM procurement.supplier_part o WHERE o.part_id = sp.part_id AND o.is_preferred AND NOT o.is_archived)
                  ORDER BY sp.id LIMIT 1)$$,
    '23505', 'ADR 0030: a part has at most one active primary supplier');
RESET ROLE;
INSERT INTO procurement.supplier (code, name, country_code, default_lead_time_days) VALUES ('T03-OFF', 'T03 supplier with an archived offer', 'DE', 10);
INSERT INTO procurement.supplier_part (supplier_id, part_id, moq, pack_size, lead_time_days, is_archived, archived_at)
SELECT id, (SELECT min(part_id) FROM procurement.supplier_part), 1, 1, 10, true, now() FROM procurement.supplier WHERE code = 'T03-OFF';
INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
SELECT s.id, (SELECT min(id) FROM inventory.warehouse), '00000000-0000-4000-8000-000000000002' FROM procurement.supplier s WHERE s.code = 'T03-OFF';
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.purchase_order po JOIN procurement.supplier s ON s.id = po.supplier_id WHERE s.code = 'T03-OFF' AND po.status = 'draft') AND NOT EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id WHERE s.code = 'T03-OFF' AND NOT sp.is_archived) AND EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id WHERE s.code = 'T03-OFF'),
    $$INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity, unit_price)
      SELECT po.id, sp.part_id, 1, 1 FROM procurement.purchase_order po
      JOIN procurement.supplier s ON s.id = po.supplier_id AND s.code = 'T03-OFF'
      JOIN procurement.supplier_part sp ON sp.supplier_id = s.id$$,
    'SS500', 'ADR 0030: a purchase-order line refuses an archived part supplier');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id WHERE s.code = 'T03-OFF' AND sp.is_archived),
    $$INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
      SELECT sp.id, current_date + 1, 9.99, 'EUR' FROM procurement.supplier_part sp JOIN procurement.supplier s ON s.id = sp.supplier_id AND s.code = 'T03-OFF'$$,
    'SS500', 'ADR 0030: an archived part supplier gets no new price');
SET LOCAL ROLE smartspare_api;

-- PR 7k3c2 (ADR 0030 decision 4): the default lead time and Forecasting's lead-time copies.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.lead_time_policy),$$UPDATE procurement.lead_time_policy SET default_lead_time_days = 20$$, 'SS301',
                            'ADR 0030: only Procurement.Supplier.Edit changes the default lead time, in the database too');
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.lead_time_policy),$$UPDATE procurement.lead_time_policy SET default_lead_time_days = 0$$, '23514',
                            'ADR 0030: the default lead time is 1 to 365 days');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.primary_supplier_copy (part_id, lead_time_days, source_occurred_at) VALUES (-1, 10, now())$$, 'ADR 0030: the lead-time copy is written only by forecast.apply_primary_suppliers');
SELECT forecast.apply_primary_suppliers(now(), ARRAY[-7302]::bigint[], ARRAY[1]::integer[], ARRAY[14]::smallint[]);
SELECT forecast.apply_primary_suppliers(now() - interval '1 hour', ARRAY[-7302]::bigint[], ARRAY[2]::integer[], ARRAY[40]::smallint[]);
SELECT pg_temp.ok((SELECT lead_time_days = 14 AND supplier_id = 1 FROM forecast.primary_supplier_copy WHERE part_id = -7302),
                  'ADR 0030: an older PrimarySupplierChanged never overwrites a newer one in the copy');

-- PR 8c1 (ADR 0034 decision 1 and its amendment): Forecasting's demand copy and Inventory's publication state.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.demand_week_copy (warehouse_id, week_start, part_id, sale_qty, repair_qty, planned_kit_qty) VALUES (1, DATE '2020-01-06', -1, 1, 0, 0)$$,
                             'ADR 0034: the demand copy is written only by forecast.apply_demand_week');
SELECT pg_temp.expect_denied($$INSERT INTO inventory.demand_week_publication (warehouse_id, week_start) VALUES (1, DATE '2020-01-06')$$,
                             'ADR 0034: the publication state of demand weeks is written only by its triggers and the claim');
SELECT pg_temp.expect_denied($$INSERT INTO inventory.service_line_plan (service_order_line_id, planned_qty) VALUES (-1, 1)$$,
                             'ADR 0034 amendment: planned-kit shares are written only by inventory.record_planned_kit');
SELECT forecast.apply_demand_week(1::smallint, DATE '2020-01-06', 5, ARRAY[-7302]::bigint[], ARRAY[3]::numeric[], ARRAY[0]::numeric[], ARRAY[0]::numeric[]);
SELECT forecast.apply_demand_week(1::smallint, DATE '2020-01-06', 4, ARRAY[-7302]::bigint[], ARRAY[9]::numeric[], ARRAY[0]::numeric[], ARRAY[0]::numeric[]);
SELECT pg_temp.ok((SELECT sale_qty = 3 FROM forecast.demand_week_copy WHERE warehouse_id = 1 AND week_start = DATE '2020-01-06' AND part_id = -7302),
                  'ADR 0034: an older DemandWeekChanged never overwrites a newer one in the copy');
SELECT forecast.apply_demand_week(1::smallint, DATE '2020-01-06', 6, ARRAY[]::bigint[], ARRAY[]::numeric[], ARRAY[]::numeric[], ARRAY[]::numeric[]);
SELECT pg_temp.ok(NOT EXISTS (SELECT 1 FROM forecast.demand_week_copy WHERE warehouse_id = 1 AND week_start = DATE '2020-01-06'),
                  'ADR 0034: a newer week without demand clears that week in the copy');
SELECT pg_temp.expect_denied($$UPDATE fleet.service_order_line SET qty_planned = 0 WHERE id = -1$$,
                             'ADR 0034 amendment: the planned-kit share of a line is set only by the completion trigger and the backfill');
SELECT pg_temp.expect_denied($$SELECT fleet.backfill_planned_kit()$$,
                             'ADR 0034 amendment: the planned-kit backfill runs only as the owner (the migration, an operator''s repair)');

-- PR 8c2a (ADR 0034 decision 1): Forecasting's demand-key and part copies and Inventory's key publication state.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.demand_key_copy (part_id, current_part_id, group_id, factor) VALUES (-1, -2, -2, 1)$$,
                             'ADR 0034: the demand-key copy is written only by forecast.apply_demand_keys');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at) VALUES (-1, 'JD', 'X', 'X', 'PCS', true, now())$$,
                             'MODULE_MAPPING X17: the part copy is written only by forecast.apply_parts');
SELECT pg_temp.expect_denied($$UPDATE inventory.demand_key_publication SET dirty_since = now()$$,
                             'ADR 0034: the publication state of the demand keys is written only by its trigger and the claim');
SELECT forecast.apply_demand_keys(7, ARRAY[-7302]::bigint[], ARRAY[-7303]::bigint[], ARRAY[-7303]::bigint[], ARRAY[2]::numeric[]);
SELECT forecast.apply_demand_keys(6, ARRAY[-7302]::bigint[], ARRAY[-7304]::bigint[], ARRAY[-7304]::bigint[], ARRAY[1]::numeric[]);
SELECT pg_temp.ok((SELECT current_part_id = -7303 AND factor = 2 FROM forecast.demand_key_copy WHERE part_id = -7302),
                  'ADR 0034: an older PartDemandKeysChanged never overwrites a newer set in the copy');
SELECT forecast.apply_parts(now(), ARRAY[-7302]::bigint[], ARRAY[3]::smallint[], ARRAY['JD'], ARRAY['N-1'], ARRAY['New'], ARRAY['PCS'], ARRAY[true]);
SELECT forecast.apply_parts(now() - interval '1 hour', ARRAY[-7302]::bigint[], ARRAY[NULL]::smallint[], ARRAY['JD'], ARRAY['O-1'], ARRAY['Old'], ARRAY['PCS'], ARRAY[false]);
SELECT pg_temp.ok((SELECT oem_part_number = 'N-1' AND brand_id = 3 AND is_active FROM forecast.part_snapshot WHERE part_id = -7302),
                  'MODULE_MAPPING X17: an older PartCatalogChanged never overwrites a newer part in the copy');
-- PR 8f2a (STAGE_8_PLAN 15.15): the category arrives with the part; a newer message without one keeps the copied category.
SELECT forecast.apply_parts(now() + interval '1 hour', ARRAY[-7302]::bigint[], ARRAY[3]::smallint[], ARRAY['JD'], ARRAY['N-2'], ARRAY['New'], ARRAY['PCS'], ARRAY[true], ARRAY['AIR_FILTER']);
SELECT forecast.apply_parts(now() + interval '2 hours', ARRAY[-7302]::bigint[], ARRAY[3]::smallint[], ARRAY['JD'], ARRAY['N-3'], ARRAY['New'], ARRAY['PCS'], ARRAY[true]);
SELECT pg_temp.ok((SELECT oem_part_number = 'N-3' AND category_code = 'AIR_FILTER' FROM forecast.part_snapshot WHERE part_id = -7302),
                  'STAGE_8_PLAN 15.15: the part copy keeps its category when a newer message carries none');

-- PR 8c2b (ADR 0034 decision 1): Forecasting's warehouse and route copies, the supplier terms, and Inventory's route marks.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at) VALUES (-1, 'X', 'X', false, false, now())$$,
                             'ADR 0034: the warehouse copy is written only by forecast.apply_warehouses');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.route_copy (from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur) VALUES (-1, -2, 1, 1, 1)$$,
                             'ADR 0034: the route copy is written only by forecast.apply_routes');
SELECT pg_temp.expect_denied($$UPDATE inventory.route_publication SET dirty_since = now()$$,
                             'ADR 0034: the route marks are written only by their trigger and the claim');
SELECT forecast.apply_warehouses(now(), ARRAY[-31]::smallint[], ARRAY['NEW'], ARRAY['New name'], ARRAY[false], ARRAY[false]);
SELECT forecast.apply_routes(now(), -31::smallint, ARRAY[-32]::smallint[], ARRAY[100]::numeric[], ARRAY[2]::numeric[], ARRAY[80]::numeric[]);
SELECT forecast.apply_warehouses(now() - interval '1 hour', ARRAY[-31]::smallint[], ARRAY['OLD'], ARRAY['Old name'], ARRAY[false], ARRAY[true]);
SELECT forecast.apply_routes(now() - interval '1 hour', -31::smallint, ARRAY[]::smallint[], ARRAY[]::numeric[], ARRAY[]::numeric[], ARRAY[]::numeric[]);
SELECT pg_temp.ok((SELECT code = 'NEW' AND NOT is_archived FROM forecast.warehouse_copy WHERE warehouse_id = -31)
                  AND (SELECT count(*) = 1 FROM forecast.route_copy WHERE from_warehouse_id = -31 AND to_warehouse_id = -32 AND transit_hours = 2),
                  'ADR 0034: an older WarehouseCatalogChanged never overwrites newer warehouse fields or routes in the copy');
SELECT forecast.apply_primary_suppliers(now() + interval '1 hour', ARRAY[-7302]::bigint[], ARRAY[1]::integer[], ARRAY[14]::smallint[],
                                        ARRAY[5]::numeric[], ARRAY[2]::numeric[], ARRAY[19.10]::numeric[], ARRAY['EUR']);
SELECT pg_temp.ok((SELECT moq = 5 AND pack_size = 2 AND unit_price = 19.10 AND currency_code = 'EUR' FROM forecast.primary_supplier_copy WHERE part_id = -7302),
                  'STAGE_8_PLAN 2.1: the primary supplier copy keeps the order terms and the price in effect');

-- PR 8d (#104, US08): unflagging exceptional demand needs Inventory.Demand.Flag in the database too.
SELECT pg_temp.act_as('jonas.balciunas');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Demand.Flag') AND EXISTS (SELECT 1 FROM inventory.demand_exception),
    $$SELECT inventory.unflag_exceptional_demand(e.movement_id, e.movement_occurred_at, 'Not mine to change')
      FROM inventory.demand_exception e ORDER BY e.movement_id LIMIT 1$$,
    'SS301', 'US08: removing an exceptional-demand flag needs Inventory.Demand.Flag, in the database too');

-- PR 8f1a (ADR 0034 amendment 4): the API never writes a model file, and nobody pins a model by a direct update.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.ml_model_artifact (model_version_id, content, sha256, size_bytes) VALUES (-1, '\x00', repeat('0', 64), 1)$$,
                             'ADR 0034 amendment 4: only the training job (app_ml) stores a model file');
SELECT pg_temp.expect_denied($$UPDATE forecast.ml_model_version SET is_pinned = true WHERE id = -1$$,
                             'ADR 0034 amendment 4: a model is pinned only through the audited pin function, never by a direct update');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.backtest_series (model_version_id, warehouse_id, group_id, demand_class_code, selected_method, by_class_fallback) VALUES (-1, 1, 1, 'LUMPY', 'zero', false)$$,
                             'STAGE_8_PLAN 4.4: only the training job (app_ml) stores backtest results');

SELECT pg_temp.expect_denied($$INSERT INTO forecast.policy_gate (model_version_id, series_count, policy_rmsse, served_share) VALUES (-1, 1, 0, 0)$$,
                             'ADR 0034 amendment 6: only the training job (app_ml) stores the served policy''s score');
SELECT pg_temp.expect_denied($$SELECT forecast.promote_policy(-1)$$,
                             'ADR 0034 amendment 6: only the training job (app_ml) runs the gate');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.series_plan (forecast_run_id, warehouse_id, part_id, pooled, mean_weekly_demand, sigma, lead_time_weeks, lead_time_source, z, review_weeks, safety_stock_qty, safety_stock_source, reorder_point_qty, base_over_review, maintenance_over_cover, lead_time_buffer) VALUES (-1, 1, 1, false, 0, 0, 0, 'none', 0, 1, 0, 'computed', 0, 0, 0, 0)$$,
                             'STAGE_8_PLAN 5.1: only the forecast run (app_ml) writes a hub x part plan');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.interval_calibration (model_version_id, policy, band, lower_error, upper_error) VALUES (-1, 'choice', 1, 0, 0)$$,
                             'STAGE_8_PLAN 5.1: only the training job (app_ml) stores the interval calibration');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.run_issue (forecast_run_id, issue_no, code, detail) VALUES (-1, 1, 'EMPTY_SERIES', 'x')$$,
                             'STAGE_8_PLAN 15.8: only the forecast run (app_ml) records a run issue');
SELECT pg_temp.expect_denied($$SELECT forecast.expire_superseded_recommendations(-1)$$,
                             'STAGE_8_PLAN 5.3: only the forecast run (app_ml) expires the open proposals of earlier runs');
SELECT pg_temp.expect_denied($$SELECT forecast.clear_run_recommendations(-1)$$,
                             'ADR 0035: only the forecast run (app_ml) clears its own open proposals before it is computed again');

SELECT pg_temp.expect_denied($$SELECT forecast.claim_forecast_run('api', 120, 3)$$,
                             'ADR 0035: only a job (app_ml) claims a forecast run');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.forecast_run (status, horizon_weeks, first_week, triggered_by, started_at) VALUES ('succeeded', 12, DATE '2026-12-07', 'scheduler', now())$$,
                             'ADR 0035: the API stores a run only through start_forecast_run');

-- PR 8g2b2 (ADR 0035): requesting a forecast run needs Forecasting.Run.Start in the database too.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Forecasting.Run.Start') AND EXISTS (SELECT 1 FROM forecast.planning_policy WHERE id = 1),
    $$SELECT forecast.start_forecast_run('all')$$,
    'SS301', 'ADR 0035: requesting a forecast run needs Forecasting.Run.Start, in the database too');
-- PR 8g2d (STAGE_8_PLAN 15.11, 15.36): a try-a-series call is recorded only through record_prediction_try, which needs
-- Forecasting.Prediction.Try in the database too; only a forecast run (app_ml) purges the records.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.prediction_try (user_id, weeks, demand_class_code, method, model_compared) VALUES (gen_random_uuid(), 3, 'LUMPY', 'tsb', true)$$,
                             'STAGE_8_PLAN 15.36: the API records a try only through record_prediction_try');
SELECT pg_temp.expect_denied($$SELECT forecast.purge_prediction_tries(90)$$,
                             'STAGE_8_PLAN 15.36: only the forecast run (app_ml) purges the try records');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Forecasting.Prediction.Try'),
    $$SELECT forecast.record_prediction_try(3, 'LUMPY', 'tsb', true)$$,
    'SS301', 'STAGE_8_PLAN 15.11: trying a series needs Forecasting.Prediction.Try, in the database too');
SELECT pg_temp.act_as('ignas.zukauskas');                -- a planner tries series
SELECT forecast.record_prediction_try(3, 'LUMPY', 'tsb', true);
SELECT pg_temp.ok(pg_temp.holds('Forecasting.Prediction.Try')
                  AND EXISTS (SELECT 1 FROM forecast.prediction_try WHERE user_id = util.current_app_user() AND weeks = 3 AND method = 'tsb'),
                  'STAGE_8_PLAN 15.36: a planner''s try is recorded for the planner, without the series');
-- PR 9b (STAGE_9_PLAN 1): the KPI dashboard's figures come only from mart.kpi_dashboard, which needs Reporting.Kpi.View in
-- the database too; a planner gets one row per measured KPI (KPI-01 needs the simulation and has none).
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Reporting.Kpi.View'),
    $$SELECT * FROM mart.kpi_dashboard()$$,
    'SS301', 'STAGE_9_PLAN 1: the KPI dashboard needs Reporting.Kpi.View, in the database too');
SELECT pg_temp.act_as('ignas.zukauskas');
SELECT pg_temp.ok(pg_temp.holds('Reporting.Kpi.View')
                  AND (SELECT array_agg(kpi_code ORDER BY kpi_code) FROM mart.kpi_dashboard()) = ARRAY['KPI-02', 'KPI-03', 'KPI-04', 'KPI-05'],
                  'STAGE_9_PLAN 1: a planner reads the figures of KPI-02 to KPI-05 from mart.kpi_dashboard');
-- #649: the suite runs on the demo dataset, so its marker must be found; this fails if T001's file hashes change.
SELECT pg_temp.ok(mart.holds_demo_data(), '#649: the demo dataset (T001) is recognised by the hashes of its import batches');
-- PR 9d (STAGE_9_PLAN 3, #307): the audit ledger comes only from mart.audit_ledger, which needs Audit.Log.View in the
-- database too; the sponsor (the BA's auditor) reads the newest entries, at most the limit asked for.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Audit.Log.View'),
    $$SELECT * FROM mart.audit_ledger(NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 5)$$,
    'SS301', 'STAGE_9_PLAN 3: the audit ledger needs Audit.Log.View, in the database too');
SELECT pg_temp.act_as('vida.mockute');
SELECT pg_temp.ok(pg_temp.holds('Audit.Log.View')
                  AND (SELECT count(*) FROM mart.audit_ledger(NULL, NULL, NULL, NULL, NULL, NULL, NULL, NULL, 5)) BETWEEN 1 AND 5,
                  'STAGE_9_PLAN 3: the sponsor reads the newest audit entries from mart.audit_ledger, at most the limit');
-- PR 8f1c (ADR 0034 amendment 4): pinning a model needs Forecasting.Model.Manage in the database too.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Forecasting.Model.Manage') AND EXISTS (SELECT 1 FROM forecast.ml_model_version),
    $$SELECT forecast.set_model_pinned((SELECT min(id) FROM forecast.ml_model_version), true, 'Not mine to pin')$$,
    'SS301', 'ADR 0034 amendment 4: pinning a model needs Forecasting.Model.Manage, in the database too');

-- PR 8g2a (STAGE_8_PLAN 5.1): the planning policy is one row; only a holder of Forecasting.Policy.Edit changes it, in the
-- database too, and no application role adds or removes a row.
SELECT pg_temp.act_as('ignas.zukauskas');                -- a planner runs forecasts but does not set the policy
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Forecasting.Policy.Edit') AND EXISTS (SELECT 1 FROM forecast.planning_policy WHERE id = 1),
    $$UPDATE forecast.planning_policy SET service_level = 0.990 WHERE id = 1$$,
    'SS301', 'STAGE_8_PLAN 5.1: changing the planning policy needs Forecasting.Policy.Edit, in the database too');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.planning_policy (id, service_level, review_weeks, horizon_weeks) VALUES (1, 0.9, 1, 12)$$,
                             'STAGE_8_PLAN 5.1: no application role adds a planning policy (the seed row is the policy)');
SELECT pg_temp.expect_denied($$DELETE FROM forecast.planning_policy$$,
                             'STAGE_8_PLAN 5.1: no application role removes the planning policy');
SELECT pg_temp.act_as('admin.smartspare');
UPDATE forecast.planning_policy SET service_level = 0.960 WHERE id = 1;   -- a real change: an unchanged row is not audited
SELECT pg_temp.ok(pg_temp.holds('Forecasting.Policy.Edit') AND (SELECT service_level FROM forecast.planning_policy) = 0.960,
                  'STAGE_8_PLAN 5.1: an administrator changes the planning policy');
UPDATE forecast.planning_policy SET service_level = 0.950 WHERE id = 1;   -- back to the seed value
RESET ROLE;                                               -- the audit trail is read by the owner, not by app_write
SELECT pg_temp.ok(EXISTS (SELECT 1 FROM audit.audit_log WHERE table_name = 'forecast.planning_policy' AND action = 'UPDATE'),
                  'STAGE_8_PLAN 5.1: a change of the planning policy is audited');
SET LOCAL ROLE smartspare_api;                            -- back to the API login this part of the suite runs as
-- STAGE_9_PLAN 8 R4: a stock adjustment needs Inventory.Stock.Adjust and the hub in the database too, and no other movement
-- type is inserted directly by an application role (each has its SECURITY DEFINER function).
CREATE TEMP TABLE t03_ledger_row ON COMMIT DROP AS
    SELECT b.warehouse_id, b.part_id FROM inventory.stock_balance b
    JOIN inventory.warehouse w ON w.id = b.warehouse_id JOIN catalog.part p ON p.id = b.part_id
    WHERE w.code = 'KLP' AND NOT p.is_archived ORDER BY b.part_id LIMIT 1;
SELECT pg_temp.act_as('ignas.zukauskas');                 -- INVENTORY_PLANNER: no Inventory.Stock.Adjust
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Stock.Adjust') AND pg_temp.has_rows('t03_ledger_row'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
      SELECT now(), r.warehouse_id, r.part_id, 'ADJUSTMENT_IN', 1, (SELECT id FROM inventory.adjustment_reason WHERE code = 'FOUND'), 'T03'
      FROM t03_ledger_row r$$,
    'SS301', 'R4: a stock adjustment needs Inventory.Stock.Adjust, in the database too');
SELECT pg_temp.act_as('egle.stankeviciute');             -- WAREHOUSE_KEEPER of KLP
SELECT pg_temp.expect_error(
    pg_temp.holds('Inventory.Stock.Adjust') AND NOT pg_temp.holds('Organisation.Scope.AllHubs')
    AND EXISTS (SELECT 1 FROM inventory.warehouse WHERE code = 'PNV' AND NOT is_archived) AND pg_temp.has_rows('t03_ledger_row'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, adjustment_reason_id, note)
      SELECT now(), (SELECT id FROM inventory.warehouse WHERE code = 'PNV'), r.part_id, 'ADJUSTMENT_IN', 1,
             (SELECT id FROM inventory.adjustment_reason WHERE code = 'FOUND'), 'T03'
      FROM t03_ledger_row r$$,
    'SS302', 'R4: a keeper adjusts the stock of the own hub only, in the database too');
SELECT pg_temp.expect_error(
    pg_temp.holds('Inventory.Stock.Adjust') AND pg_temp.has_rows('t03_ledger_row'),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, external_doc_ref)
      SELECT now(), r.warehouse_id, r.part_id, 'ISSUE_SALE', 1, 'T03-POS-1' FROM t03_ledger_row r$$,
    'SS301', 'R4: no application role inserts a non-adjustment movement directly (each has its function)');
-- STAGE_9_PLAN 8 R5: a direct insert of a transfer or a purchase order needs the create permission and starts in its first
-- state (a proposal; a draft of the session's user), so no application role inserts an order already approved.
SELECT pg_temp.act_as('mantas.petrauskas');               -- SERVICE_ENGINEER: neither create permission
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Transfer.Create') AND (SELECT count(*) FROM inventory.warehouse WHERE code IN ('KLP', 'PNV')) = 2,
    $$INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by)
      SELECT (SELECT id FROM inventory.warehouse WHERE code = 'KLP'), (SELECT id FROM inventory.warehouse WHERE code = 'PNV'), util.current_app_user()$$,
    'SS301', 'R5: a direct transfer insert needs Inventory.Transfer.Create');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.PurchaseOrder.Create') AND EXISTS (SELECT 1 FROM procurement.supplier WHERE NOT is_archived),
    $$INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
      SELECT (SELECT min(id) FROM procurement.supplier WHERE NOT is_archived), (SELECT id FROM inventory.warehouse WHERE code = 'KLP'), util.current_app_user()$$,
    'SS301', 'R5: a direct purchase order insert needs Procurement.PurchaseOrder.Create');
SELECT pg_temp.act_as('ignas.zukauskas');                 -- INVENTORY_PLANNER: creates transfers and purchase orders
SELECT pg_temp.expect_error(
    pg_temp.holds('Inventory.Transfer.Create') AND (SELECT count(*) FROM inventory.warehouse WHERE code IN ('KLP', 'PNV')) = 2,
    $$INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, status, requested_by, approved_by, approved_at)
      SELECT (SELECT id FROM inventory.warehouse WHERE code = 'KLP'), (SELECT id FROM inventory.warehouse WHERE code = 'PNV'), 'approved',
             util.current_app_user(), '00000000-0000-4000-8000-0000000000bb', now()$$,
    'SS301', 'R5: no transfer is inserted already approved, whatever the role holds');
SELECT pg_temp.expect_error(
    pg_temp.holds('Procurement.PurchaseOrder.Create') AND EXISTS (SELECT 1 FROM procurement.supplier WHERE NOT is_archived),
    $$INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
      SELECT (SELECT min(id) FROM procurement.supplier WHERE NOT is_archived), (SELECT id FROM inventory.warehouse WHERE code = 'KLP'),
             '00000000-0000-4000-8000-0000000000bb'$$,
    'SS301', 'R5: a new purchase order is created by the session''s user, never a forged creator (the four-eyes rule)');
-- PR 9e (STAGE_9_PLAN 4, #479): a counter sale needs Inventory.Sale.Record in the database too, and a keeper's sale posts
-- one ISSUE_SALE with its receipt number through the ledger.
SELECT pg_temp.act_as('ignas.zukauskas');                 -- INVENTORY_PLANNER: no Inventory.Sale.Record
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Sale.Record') AND pg_temp.has_rows('t03_ledger_row'),
    $$SELECT inventory.record_counter_sale(r.warehouse_id, r.part_id, 1, 'T03-POS-2') FROM t03_ledger_row r$$,
    'SS301', '9e: a counter sale needs Inventory.Sale.Record, in the database too');
SELECT pg_temp.act_as('egle.stankeviciute');             -- WAREHOUSE_KEEPER of KLP
CREATE TEMP TABLE t03_sale ON COMMIT DROP AS
    SELECT inventory.record_counter_sale(r.warehouse_id, r.part_id, 1, 'T03-POS-3') AS movement_id
    FROM t03_ledger_row r JOIN inventory.stock_balance b USING (warehouse_id, part_id) WHERE b.on_hand_qty - b.reserved_qty >= 1;
SELECT pg_temp.ok(pg_temp.holds('Inventory.Sale.Record')
                  AND (SELECT m.movement_type_code = 'ISSUE_SALE' AND m.external_doc_ref = 'T03-POS-3' AND m.created_by = util.current_app_user()
                       FROM inventory.stock_movement m JOIN t03_sale s ON s.movement_id = m.id),
                  '9e: a keeper''s counter sale posts one ISSUE_SALE with its receipt number, attributed to the session user');
SELECT pg_temp.act_as('egle.stankeviciute');             -- the actor the next block starts from

-- PR 8g1a1 (STAGE_8_PLAN 14.2): the stock levels and their "set by planner" mark need Inventory.Stock.EditLevels in the
-- database too, and the mark is stamped from the session, never taken from the statement.
CREATE TEMP TABLE t03_level_row ON COMMIT DROP AS
    SELECT warehouse_id, part_id FROM inventory.warehouse_part WHERE is_stocked ORDER BY warehouse_id, part_id LIMIT 1;
SELECT pg_temp.act_as('jonas.balciunas');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Stock.EditLevels') AND pg_temp.has_rows('t03_level_row'),
    $$UPDATE inventory.warehouse_part wp SET safety_stock_qty = wp.safety_stock_qty + 1 FROM t03_level_row r
      WHERE (wp.warehouse_id, wp.part_id) = (r.warehouse_id, r.part_id)$$,
    'SS301', 'STAGE_8_PLAN 14.2: changing the stock levels needs Inventory.Stock.EditLevels, in the database too');
SELECT pg_temp.act_as('rasa.kazlauskiene');
UPDATE inventory.warehouse_part wp SET safety_stock_qty = wp.safety_stock_qty + 1 FROM t03_level_row r
 WHERE (wp.warehouse_id, wp.part_id) = (r.warehouse_id, r.part_id);
SELECT pg_temp.ok(pg_temp.holds('Inventory.Stock.EditLevels')
                  AND (SELECT wp.levels_set_by = util.current_app_user() AND wp.levels_set_at = now()
                       FROM inventory.warehouse_part wp JOIN t03_level_row r USING (warehouse_id, part_id)),
                  'STAGE_8_PLAN 14.2: a planner''s level change marks the levels with the session''s account and time');
UPDATE inventory.warehouse_part wp SET levels_set_by = '00000000-0000-4000-8000-000000000013' FROM t03_level_row r
 WHERE (wp.warehouse_id, wp.part_id) = (r.warehouse_id, r.part_id);
SELECT pg_temp.ok((SELECT wp.levels_set_by = util.current_app_user()
                   FROM inventory.warehouse_part wp JOIN t03_level_row r USING (warehouse_id, part_id)),
                  'STAGE_8_PLAN 14.2: the mark cannot name another account (the database stamps the session''s)');
SELECT pg_temp.act_as('jonas.balciunas');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Inventory.Stock.EditLevels')
    AND (SELECT wp.levels_set_by IS NOT NULL FROM inventory.warehouse_part wp JOIN t03_level_row r USING (warehouse_id, part_id)),
    $$UPDATE inventory.warehouse_part wp SET levels_set_by = NULL, levels_set_at = NULL FROM t03_level_row r
      WHERE (wp.warehouse_id, wp.part_id) = (r.warehouse_id, r.part_id)$$,
    'SS301', 'STAGE_8_PLAN 14.2: "Revert to computed" needs Inventory.Stock.EditLevels, in the database too');
SELECT pg_temp.act_as('rasa.kazlauskiene');
CREATE TEMP TABLE t03_level_before ON COMMIT DROP AS
    SELECT wp.safety_stock_qty, wp.max_stock_qty FROM inventory.warehouse_part wp JOIN t03_level_row r USING (warehouse_id, part_id);
UPDATE inventory.warehouse_part wp SET levels_set_by = NULL, levels_set_at = NULL FROM t03_level_row r
 WHERE (wp.warehouse_id, wp.part_id) = (r.warehouse_id, r.part_id);
SELECT pg_temp.ok((SELECT wp.levels_set_by IS NULL AND wp.levels_set_at IS NULL AND wp.safety_stock_qty = b.safety_stock_qty
                          AND wp.max_stock_qty IS NOT DISTINCT FROM b.max_stock_qty
                   FROM inventory.warehouse_part wp JOIN t03_level_row r USING (warehouse_id, part_id) CROSS JOIN t03_level_before b),
                  'STAGE_8_PLAN 14.2: "Revert to computed" clears the mark and keeps the stored levels');

-- PR 8g1a2 (STAGE_8_PLAN 2.2): a snapshot's answers are written only by forecast.apply_stock_positions, and its hubs are fixed.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.snapshot_stock_input (snapshot_id, warehouse_id, part_id, available_qty, in_transit_qty, safety_stock_qty, levels_set_by_planner) VALUES (-1, 1, 1, 0, 0, 0, false)$$,
                             'STAGE_8_PLAN 2.2: the snapshot''s stock input is written only by forecast.apply_stock_positions');
SELECT pg_temp.expect_denied($$INSERT INTO forecast.snapshot_answer (snapshot_id, warehouse_id, source, captured_at, line_count) VALUES (-1, 1, 'stock', now(), 0)$$,
                             'STAGE_8_PLAN 2.2: a hub''s answer is recorded only by its apply function');
SELECT pg_temp.expect_denied($$UPDATE forecast.planning_snapshot SET expected_hubs = '{}' WHERE false$$,
                             'STAGE_8_PLAN 2.2: the hubs a snapshot waits for are fixed at the request');
SELECT pg_temp.ok(NOT forecast.apply_stock_positions(-1, 1::smallint, now(), ARRAY[]::bigint[], ARRAY[]::numeric[], ARRAY[]::numeric[],
                                                     ARRAY[]::numeric[], ARRAY[]::numeric[], ARRAY[]::boolean[], ARRAY[]::text[], ARRAY[]::timestamptz[]),
                  'STAGE_8_PLAN 2.2: an answer for an unknown (or finished) snapshot changes nothing');

-- PR 8g1b1 (STAGE_8_PLAN 2.3): Fleet's maintenance answer is written only by forecast.apply_maintenance_demand.
SELECT pg_temp.expect_denied($$INSERT INTO forecast.snapshot_maintenance_input (snapshot_id, warehouse_id, part_id, week_start, source, quantity, uncalibrated_qty, attach_rate, machine_count) VALUES (-1, 1, 1, '2026-11-30', 'projected', 0, 0, 1, 0)$$,
                             'STAGE_8_PLAN 2.3: the snapshot''s maintenance input is written only by forecast.apply_maintenance_demand');
SELECT pg_temp.ok(NOT forecast.apply_maintenance_demand(-1, 1::smallint, now(), ARRAY[]::bigint[], ARRAY[]::date[], ARRAY[]::numeric[],
                                                        ARRAY[]::numeric[], ARRAY[]::numeric[], ARRAY[]::text[], ARRAY[]::integer[], ARRAY[]::text[]),
                  'STAGE_8_PLAN 2.3: a maintenance answer for an unknown (or finished) snapshot changes nothing');

-- PR 7k4a: responsible employees of suppliers need Procurement.Supplier.Edit and a supplier role.
SELECT pg_temp.act_as('egle.stankeviciute');
SELECT pg_temp.expect_error(
    NOT pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'BALTIC-AP'),
    $$INSERT INTO procurement.supplier_responsible (supplier_id, employee_id, assignment_role)
      SELECT id, '00000000-0000-4000-8000-000000000006', 'BUYER' FROM procurement.supplier WHERE code = 'BALTIC-AP'$$,
    'SS301', 'PR 7k4a: assigning a supplier responsible needs Procurement.Supplier.Edit, in the database too');
SELECT pg_temp.act_as('admin.smartspare');
SELECT pg_temp.expect_error(
    pg_temp.holds('Procurement.Supplier.Edit') AND EXISTS (SELECT 1 FROM procurement.supplier WHERE code = 'BALTIC-AP') AND EXISTS (SELECT 1 FROM ref.assignment_role WHERE code = 'KEEPER' AND record_kind <> 'supplier') AND NOT EXISTS (SELECT 1 FROM ref.assignment_role WHERE code = 'KEEPER' AND record_kind = 'supplier'),
    $$INSERT INTO procurement.supplier_responsible (supplier_id, employee_id, assignment_role)
      SELECT id, '00000000-0000-4000-8000-000000000006', 'KEEPER' FROM procurement.supplier WHERE code = 'BALTIC-AP'$$,
    '23503', 'PR 7k4a: a supplier responsible has a supplier role (KEEPER belongs to warehouses)');

-- Superadministrator (ADR 0028): every permission, no scope limit, but never past the database invariants or the
-- four-eyes rule. Prepared as the owner (a pending order of the superadministrator), checked as the API login.
RESET ROLE;
UPDATE procurement.purchase_order SET created_by = '00000000-0000-4000-8000-000000000013', total_amount = greatest(total_amount, 6000)
 WHERE id = (SELECT min(id) FROM procurement.purchase_order WHERE status = 'pending_approval');
SET LOCAL ROLE smartspare_api;
SELECT pg_temp.act_as('superadmin.smartspare');
SELECT pg_temp.ok((SELECT count(*) FROM iam.permission) = cardinality(util.current_app_permissions()),
                  'ADR 0028: the superadministrator holds every permission of the catalogue');
SELECT pg_temp.ok(util.require_hub((SELECT max(id) FROM inventory.warehouse)) = util.current_app_user(),
                  'ADR 0028: the superadministrator writes at every hub without an assignment');
SELECT pg_temp.expect_error(
    (SELECT created_by = util.current_app_user() AND approval_required FROM procurement.purchase_order WHERE id = (SELECT min(id) FROM procurement.purchase_order WHERE status = 'pending_approval')),
    $$SELECT procurement.approve_purchase_order((SELECT min(id) FROM procurement.purchase_order WHERE status = 'pending_approval'))$$,
    'SS301', 'ADR 0028: the four-eyes rule binds the superadministrator too (own order above the threshold)');
SELECT pg_temp.expect_error(
    EXISTS (SELECT 1 FROM inventory.stock_balance) AND EXISTS (SELECT 1 FROM inventory.adjustment_reason WHERE code = 'LOST' AND NOT is_archived),
    $$INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, note, adjustment_reason_id, created_by)
      SELECT now(), b.warehouse_id, b.part_id, 'ADJUSTMENT_OUT', b.on_hand_qty + 1000, 'superadmin probe',
             (SELECT id FROM inventory.adjustment_reason WHERE code = 'LOST'), util.current_app_user()
      FROM inventory.stock_balance b ORDER BY b.warehouse_id, b.part_id LIMIT 1$$,
    'SS200', 'ADR 0028: the superadministrator cannot take stock below zero (ledger invariant)');

-- app_ml (jobs) --------------------------------------------------------------------------
SET LOCAL ROLE smartspare_jobs;
CALL mart.refresh_all();
SELECT pg_temp.ok((SELECT status = 'ok' FROM mart.refresh_log ORDER BY id DESC LIMIT 1), 'app_ml: refreshes data marts (concurrently) and logs the load');
SELECT pg_temp.expect_denied($$UPDATE iam.app_user SET is_active = false WHERE false$$, 'app_ml: no access to user administration');

ROLLBACK;
