-- =============================================================================
-- T002 — Demo decisions on the real recommendations (STAGE_8_PLAN section 8, PR 8k2)
-- -----------------------------------------------------------------------------
-- NOT a migration: run after T001 and the demo pipeline ("Load demo data", the demo refresh; docs/operations/DEMO_REFRESH.md):
--   1. db/testdata/T001__demo_dataset.sql
--   2. the jobs inventory.demand-publish, forecasting.train and forecasting.forecast-run (JobRunner, --job)
--   3. psql ... -f db/testdata/T002__demo_decisions.sql
-- The demo users decide the proposals of the latest run as people would (KPI-04): about 80 % accepted, some overridden with
-- a reason, some rejected, some left open. Each decision goes through forecast.record_recommendation_decision as a demo user
-- with the real brand scope (the database twin of the decide endpoints), and its effect is applied as the consumers of
-- TransferRequested and PurchaseRequested would: Inventory creates and approves the transfer, Procurement adds the line to
-- the supplier's draft order, and the recommendation names the document, or returns to open with the refusal. The UC01
-- transfer of CP-4821 is then dispatched at Klaipėda and received at Panevėžys (UC01 step 11, US11).
-- =============================================================================
\set ON_ERROR_STOP on

SET ROLE smartspare_owner;
SET search_path = public;
SET client_min_messages = warning;

BEGIN;

-- Acts as a signed-in user the way SessionContextInterceptor does (as T001's pg_temp.t001_act_as).
CREATE FUNCTION pg_temp.t002_act_as(p_user uuid) RETURNS void LANGUAGE sql AS $$
    SELECT set_config('app.user_id', coalesce(p_user::text, ''), false),
           set_config('app.user_roles', coalesce((SELECT string_agg(r.code, ',' ORDER BY r.code)
                                                   FROM iam.app_user u JOIN iam.employee e ON e.id = u.employee_id
                                                   JOIN iam.position_role pr ON pr.position_id = e.position_id
                                                   JOIN iam.role r ON r.id = pr.role_id
                                                   WHERE u.id = p_user AND u.is_active AND NOT e.is_archived), ''), false),
           set_config('app.user_permissions', coalesce((SELECT string_agg(DISTINCT rp.permission, ',' ORDER BY rp.permission)
                                                         FROM iam.app_user u JOIN iam.employee e ON e.id = u.employee_id
                                                         JOIN iam.position_role pr ON pr.position_id = e.position_id
                                                         JOIN iam.role_permission rp ON rp.role_id = pr.role_id
                                                         WHERE u.id = p_user AND u.is_active AND NOT e.is_archived), ''), false),
           set_config('app.warehouse_ids', coalesce((SELECT string_agg(DISTINCT r.record_id::text, ',')
                                                     FROM iam.app_user u
                                                     JOIN iam.employee_responsibility r ON r.employee_id = u.employee_id AND r.record_kind = 'warehouse'
                                                     JOIN ref.assignment_role ar ON ar.record_kind = r.record_kind AND ar.code = r.assignment_role AND ar.grants_scope
                                                     WHERE u.id = p_user), ''), false),
           set_config('app.brand_ids', coalesce((SELECT string_agg(DISTINCT r.record_id::text, ',')
                                                 FROM iam.app_user u
                                                 JOIN iam.employee_responsibility r ON r.employee_id = u.employee_id AND r.record_kind = 'brand'
                                                 JOIN ref.assignment_role ar ON ar.record_kind = r.record_kind AND ar.code = r.assignment_role AND ar.grants_scope
                                                 WHERE u.id = p_user), ''), false);
$$;

DO $$
BEGIN
    IF NOT EXISTS (SELECT 1 FROM forecast.forecast_run WHERE status = 'succeeded') THEN
        RAISE EXCEPTION 'T002: no succeeded forecast run; run inventory.demand-publish, forecasting.train and forecasting.forecast-run after T001 first';
    END IF;
END $$;

-- One decision and its effect, as the decide endpoint and the consumers of its events do (PR 8i, #14).
CREATE FUNCTION pg_temp.t002_decide(p_id bigint, p_decision text, p_final_qty numeric DEFAULT NULL, p_reason text DEFAULT NULL)
RETURNS void LANGUAGE plpgsql AS $$
DECLARE
    v_rec forecast.recommendation;
    v_doc record;
BEGIN
    PERFORM forecast.record_recommendation_decision(p_id, p_decision, p_final_qty, p_reason);
    IF p_decision = 'reject' THEN
        RETURN;
    END IF;
    SELECT * INTO v_rec FROM forecast.recommendation WHERE id = p_id;
    IF v_rec.kind = 'transfer' THEN
        SELECT * INTO v_doc FROM inventory.fulfil_transfer_request(v_rec.id, v_rec.donor_warehouse_id, v_rec.warehouse_id, v_rec.part_id,
            v_rec.final_qty, v_rec.recommended_qty, CASE WHEN v_rec.status = 'overridden' THEN v_rec.decision_reason END);
        IF v_doc.error_code IS NULL THEN
            PERFORM forecast.link_recommendation_document(v_rec.id, v_doc.transfer_order_id, NULL);
        ELSE
            PERFORM forecast.reopen_recommendation(v_rec.id, format('Transfer refused by Inventory (%s): %s', v_doc.error_code, v_doc.message));
        END IF;
    ELSE
        SELECT * INTO v_doc FROM procurement.fulfil_purchase_request(v_rec.id, v_rec.supplier_id, v_rec.warehouse_id, v_rec.part_id,
            v_rec.final_qty, v_rec.recommended_qty, CASE WHEN v_rec.status = 'overridden' THEN v_rec.decision_reason END);
        IF v_doc.error_code IS NULL THEN
            PERFORM forecast.link_recommendation_document(v_rec.id, NULL, v_doc.purchase_order_id);
        ELSE
            PERFORM forecast.reopen_recommendation(v_rec.id, format('Purchase refused by Procurement (%s): %s', v_doc.error_code, v_doc.message));
        END IF;
    END IF;
END $$;

-- The brand managers decide their brands' proposals, the planner the rest and every third one (brand scope is checked in
-- the database too, #53): CP-4821 first, by Tomas, who accepts the transfer from Klaipėda to Panevėžys (UC01 step 10) and
-- leaves CP-4821's other proposals open, so Klaipėda keeps stock for the walkthrough; then in id order. About 80 % are
-- accepted, every ninth is overridden with a reason, every seventeenth rejected, every tenth left open; a part without a
-- supplier is rejected.
DO $$
DECLARE
    r      record;
    v_i    integer := 0;
    v_pack numeric;
BEGIN
    FOR r IN SELECT rc.id, rc.kind, rc.recommended_qty, rc.no_supplier, rc.supplier_id, rc.part_id, s.oem_part_number AS oem, s.brand_code AS brand,
                    rc.kind = 'transfer' AND d.code = 'KLP' AND h.code = 'PNV' AS uc01
             FROM forecast.recommendation rc
             JOIN forecast.part_snapshot s ON s.part_id = rc.part_id
             JOIN inventory.warehouse h ON h.id = rc.warehouse_id
             LEFT JOIN inventory.warehouse d ON d.id = rc.donor_warehouse_id
             WHERE rc.status = 'open' AND rc.forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded')
             ORDER BY s.oem_part_number = 'CP-4821' DESC, rc.id LOOP
        v_i := v_i + 1;
        PERFORM pg_temp.t002_act_as((CASE WHEN r.oem = 'CP-4821' THEN '00000000-0000-4000-8000-000000000001'
                                          WHEN v_i % 3 <> 2 AND r.brand IN ('CLAAS', 'LEMKEN') THEN '00000000-0000-4000-8000-000000000001'
                                          WHEN v_i % 3 <> 2 AND r.brand IN ('JD', 'VAD') THEN '00000000-0000-4000-8000-000000000002'
                                          WHEN v_i % 3 <> 2 AND r.brand IN ('CASE', 'FENDT', 'MF', 'NH') THEN '00000000-0000-4000-8000-000000000003'
                                          ELSE '00000000-0000-4000-8000-000000000009' END)::uuid);
        IF r.oem = 'CP-4821' AND r.uc01 THEN
            PERFORM pg_temp.t002_decide(r.id, 'accept');
        ELSIF r.oem = 'CP-4821' THEN
            CONTINUE;                                                                  -- stays open
        ELSIF r.no_supplier THEN
            PERFORM pg_temp.t002_decide(r.id, 'reject', NULL, 'No supplier yet; the part is ordered by hand');
        ELSIF v_i % 10 = 7 THEN
            CONTINUE;                                                                  -- stays open
        ELSIF v_i % 17 = 3 THEN
            PERFORM pg_temp.t002_decide(r.id, 'reject', NULL, 'Customer cancelled the overhaul; demand will not materialise');
        ELSIF v_i % 9 = 4 AND r.kind = 'purchase' THEN
            SELECT pack_size INTO v_pack FROM procurement.supplier_part WHERE supplier_id = r.supplier_id AND part_id = r.part_id;
            PERFORM pg_temp.t002_decide(r.id, 'override', r.recommended_qty + coalesce(v_pack, 1),
                                        'Accelerated field operations expected (rain forecast), UC01 A2');
        ELSIF v_i % 9 = 4 AND r.recommended_qty > 1 THEN
            PERFORM pg_temp.t002_decide(r.id, 'override', r.recommended_qty - 1, 'One unit will be covered by a customer return');
        ELSE
            PERFORM pg_temp.t002_decide(r.id, 'accept');
        END IF;
    END LOOP;
END $$;

-- UC01 step 11 + US11: Eglė dispatches the CP-4821 transfer at Klaipėda, Lukas receives it in Panevėžys; the administrator
-- dispatches every other approved transfer, which stays in transit.
SELECT pg_temp.t002_act_as('00000000-0000-4000-8000-000000000006');
SELECT inventory.dispatch_transfer(t.id) FROM inventory.transfer_order t
JOIN forecast.recommendation r ON r.transfer_order_id = t.id
JOIN forecast.part_snapshot s ON s.part_id = r.part_id AND s.oem_part_number = 'CP-4821'
JOIN inventory.warehouse w ON w.id = t.from_warehouse_id AND w.code = 'KLP'
WHERE t.status = 'approved' ORDER BY t.id;
SELECT pg_temp.t002_act_as('00000000-0000-4000-8000-000000000007');
SELECT inventory.receive_transfer(t.id) FROM inventory.transfer_order t
JOIN inventory.warehouse w ON w.id = t.to_warehouse_id AND w.code = 'PNV'
WHERE t.status = 'dispatched' AND t.recommendation_id IS NOT NULL ORDER BY t.id;
SELECT pg_temp.t002_act_as('00000000-0000-4000-8000-000000000011');
SELECT inventory.dispatch_transfer(t.id) FROM inventory.transfer_order t
WHERE t.status = 'approved' AND t.recommendation_id IS NOT NULL AND t.id % 2 = 0 ORDER BY t.id;

-- The draft orders the purchase decisions filled: the planner submits every other one, the approver approves two in three.
SELECT pg_temp.t002_act_as('00000000-0000-4000-8000-000000000009');
SELECT procurement.submit_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'draft' AND po.id % 2 = 1 AND EXISTS (SELECT 1 FROM procurement.purchase_request q WHERE q.purchase_order_id = po.id)
ORDER BY po.id;
SELECT pg_temp.t002_act_as('00000000-0000-4000-8000-000000000010');
SELECT procurement.approve_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'pending_approval' AND NOT po.is_urgent AND po.id % 3 <> 0
  AND EXISTS (SELECT 1 FROM procurement.purchase_request q WHERE q.purchase_order_id = po.id)
ORDER BY po.id;

-- Inventory's expected receipts of the orders just released, as the consumer of PurchaseOrderReleased does (as in T001).
SELECT inventory.apply_purchase_order_released(now(), po.id, po.number, po.supplier_id, po.warehouse_id, po.expected_arrival_date,
                                               po.revision, array_agg(l.id ORDER BY l.part_id), array_agg(l.part_id ORDER BY l.part_id),
                                               array_agg(l.quantity - l.received_qty ORDER BY l.part_id))
FROM procurement.purchase_order po JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
WHERE po.status IN ('approved', 'exported', 'partially_received')
  AND EXISTS (SELECT 1 FROM procurement.purchase_request q WHERE q.purchase_order_id = po.id)
GROUP BY po.id
ORDER BY po.id;

SELECT pg_temp.t002_act_as(NULL);
CALL mart.refresh_all();
COMMIT;

-- Summary
SELECT r.status::text AS decision, count(*) FROM forecast.recommendation r
WHERE r.forecast_run_id = (SELECT max(id) FROM forecast.forecast_run WHERE status = 'succeeded') GROUP BY 1
UNION ALL SELECT 'transfer orders', count(*) FROM inventory.transfer_order
UNION ALL SELECT 'purchase requests', count(*) FROM procurement.purchase_request
ORDER BY 1;
