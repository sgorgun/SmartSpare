-- =============================================================================
-- F01 — Forecasting fixture of the SQL test suite (not demo data)
-- -----------------------------------------------------------------------------
-- Loaded by tools/verify_database.sh after T001 and before db/tests/run_tests.sh. The demo dataset holds no forecasting
-- output since PR 8k2 (STAGE_8_PLAN 15.37): "Load demo data" gets its models, runs and recommendations from the real
-- pipeline. The SQL assertions of T01-T03 and the benchmarks (model promotion, pinning, decisions, the explanation view) are
-- written against the stand-in rows below, which were T001's sections 10-12 until then: a model registry (v1.0 promoted, v1.1
-- rejected by forecast.promote_model), two runs with synthetic weekly values (13-week mean x seasonal index) and
-- recommendations from a simplified SQL version of the engine, decided as the demo users. Run as the migrator:
--   psql ... -f db/tests/fixtures/F01_forecasting.sql
-- =============================================================================
\set ON_ERROR_STOP on

SET ROLE smartspare_owner;
SET search_path = public;
SET client_min_messages = warning;

BEGIN;
SELECT (date_trunc('week', current_date) - interval '2 weeks')::date AS go_live \gset
SELECT (:'go_live'::date - 7 * 104)                                   AS hist_start \gset

-- Acts as a signed-in user, as T001 does.
CREATE FUNCTION pg_temp.t001_act_as(p_user uuid) RETURNS void LANGUAGE sql AS $$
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
           -- #53: the brand scope of brand-scoped actions, from the same assignments as the ss:brand claims.
           set_config('app.brand_ids', coalesce((SELECT string_agg(DISTINCT r.record_id::text, ',')
                                                 FROM iam.app_user u
                                                 JOIN iam.employee_responsibility r ON r.employee_id = u.employee_id AND r.record_kind = 'brand'
                                                 JOIN ref.assignment_role ar ON ar.record_kind = r.record_kind AND ar.code = r.assignment_role AND ar.grants_scope
                                                 WHERE u.id = p_user), ''), false);
$$;

-- ---------------------------------------------------------------------------
-- 10. ML model registry, benchmarks (KPI-02) and automatic promotion
-- ---------------------------------------------------------------------------
CALL mart.refresh_all();

INSERT INTO forecast.ml_model_version (algorithm, version_label, status, training_from, training_to, holdout_from, holdout_to,
                                       hyperparameters, artifact_uri, artifact_sha256)
VALUES ('fasttree', 'v1.0', 'training', :'hist_start'::date, :'go_live'::date - 92, :'go_live'::date - 91, :'go_live'::date - 1,
        '{"numberOfTrees": 200, "numberOfLeaves": 31, "minimumExampleCountPerLeaf": 10, "learningRate": 0.1}',
        'https://smartsparedemo.blob.core.windows.net/models/fasttree-v1.0.zip', encode(sha256('model-v1.0'::bytea), 'hex'))
RETURNING id AS m10 \gset
INSERT INTO forecast.benchmark_result (model_version_id, method, demand_class_code, series_count, rmsse, mase)
SELECT :m10, m.method::forecast.forecast_method, c.code, c.n, round(m.rmsse * c.f, 4), round(m.mase * c.f, 4)
FROM (VALUES ('zero', 0.93, 0.77), ('ma3', 0.74, 1.21), ('ses', 0.69, 1.18), ('croston', 0.78, 1.26),
             ('sba', 0.77, 1.24), ('fasttree', 0.60, 1.10)) AS m (method, rmsse, mase)
CROSS JOIN (SELECT demand_class_code AS code, count(*)::int AS n,
                   CASE demand_class_code WHEN 'LUMPY' THEN 1.15 WHEN 'SMOOTH' THEN 0.80 WHEN 'ERRATIC' THEN 1.05 ELSE 1.0 END AS f
            FROM mart.mv_demand_profile GROUP BY demand_class_code) c ORDER BY 1, 2, 3, 4, 5, 6;
UPDATE forecast.ml_model_version SET status = 'candidate', rmsse = 0.6050, mase = 1.1100, mae = 0.4120, rmse = 0.9310, trained_at = now() - interval '6 days'
WHERE id = :m10;
SELECT forecast.promote_model(:m10) AS v10_promoted;              -- >= 10 % better than SES -> active

INSERT INTO forecast.ml_model_version (algorithm, version_label, status, training_from, training_to, holdout_from, holdout_to,
                                       hyperparameters, artifact_uri, artifact_sha256)
VALUES ('fasttree', 'v1.1', 'training', :'hist_start'::date + 7, :'go_live'::date - 85, :'go_live'::date - 84, :'go_live'::date - 1,
        '{"numberOfTrees": 400, "numberOfLeaves": 63, "minimumExampleCountPerLeaf": 5, "learningRate": 0.05}',
        'https://smartsparedemo.blob.core.windows.net/models/fasttree-v1.1.zip', encode(sha256('model-v1.1'::bytea), 'hex'))
RETURNING id AS m11 \gset
INSERT INTO forecast.benchmark_result (model_version_id, method, demand_class_code, series_count, rmsse, mase)
SELECT :m11, method, demand_class_code, series_count,
       CASE WHEN method = 'fasttree' THEN round(rmsse * 1.10, 4) ELSE rmsse END, mase
FROM forecast.benchmark_result WHERE model_version_id = :m10 ORDER BY 1, 2, 3, 4, 5, 6;
UPDATE forecast.ml_model_version SET status = 'candidate', rmsse = 0.6600, mase = 1.1500, trained_at = now() - interval '1 day' WHERE id = :m11;
SELECT forecast.promote_model(:m11) AS v11_promoted;              -- only ~4 % better -> rejected, v1.0 stays active

-- ---------------------------------------------------------------------------
-- 11. Forecast runs: a past run (for accuracy) and the current 8-week run
-- ---------------------------------------------------------------------------
INSERT INTO forecast.forecast_run (model_version_id, status, horizon_weeks, first_week, triggered_by, started_at, finished_at)
VALUES (:m10, 'succeeded', 8, :'go_live'::date - 28, 'scheduler', now() - interval '29 days', now() - interval '29 days' + interval '41 seconds'),
       (:m10, 'succeeded', 8, (date_trunc('week', current_date) + interval '1 week')::date, 'scheduler', now() - interval '2 hours', now() - interval '2 hours' + interval '38 seconds');
SELECT max(id) AS run_now, min(id) AS run_past FROM forecast.forecast_run \gset

-- Synthetic stand-in for ML.NET output: 13-week mean x seasonal index (documented as such).
INSERT INTO forecast.demand_forecast (forecast_run_id, warehouse_id, part_id, week_start, forecast_qty)
SELECT r.id, pr.warehouse_id, pr.part_id, (r.first_week + 7 * h)::date,
       round(coalesce(base.mean13, 0) * ac.seasonal_weight / 1.15 * (0.85 + 0.3 * random())::numeric, 3)
FROM forecast.forecast_run r
CROSS JOIN generate_series(0, 7) h
JOIN mart.mv_demand_profile pr ON true
JOIN ref.agro_calendar_week ac ON ac.iso_week = extract(week FROM (r.first_week + 7 * h))
CROSS JOIN LATERAL (SELECT sum(d.demand_qty) / 13.0 AS mean13 FROM mart.mv_weekly_demand d
                    WHERE d.warehouse_id = pr.warehouse_id AND d.part_id = pr.part_id
                      AND d.week_start >= r.first_week - 91 AND d.week_start < r.first_week) base
ORDER BY r.id, pr.warehouse_id, pr.part_id, h;

-- UC01: Panevėžys expects 4 x CP-4821 of stochastic demand in the next weeks.
INSERT INTO forecast.demand_forecast (forecast_run_id, warehouse_id, part_id, week_start, forecast_qty)
SELECT :run_now, w.id, p.id, (r.first_week + 7 * h)::date, 0.5
FROM forecast.forecast_run r, inventory.warehouse w, catalog.part p, generate_series(0, 7) h
WHERE r.id = :run_now AND w.code = 'PNV' AND p.oem_part_number = 'CP-4821'
 ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (forecast_run_id, warehouse_id, part_id, week_start) DO UPDATE SET forecast_qty = EXCLUDED.forecast_qty;

-- ---------------------------------------------------------------------------
-- 12. Recommendations (simplified SQL version of the C# rebalancing engine)
-- ---------------------------------------------------------------------------
-- The decomposed stock position of one part at one hub, as the transitional forecast.fn_stock_position computed it before
-- the recommendation engine replaced it (PR 8h): the demo loads every module, so it may read them all; the application never
-- does.
CREATE FUNCTION pg_temp.t001_stock_position(p_warehouse_id smallint, p_part_id bigint, p_forecast_run_id bigint,
                                            p_lead_time_days numeric DEFAULT NULL)
RETURNS TABLE (available_qty numeric, in_transit_qty numeric, base_demand_qty numeric, maintenance_demand_qty numeric,
               lead_time_buffer_qty numeric, safety_stock_qty numeric, net_position_qty numeric)
LANGUAGE sql STABLE AS $$
    WITH f AS (
        SELECT coalesce(sum(df.forecast_qty), 0) AS total, coalesce(avg(df.forecast_qty), 0) AS weekly
        FROM forecast.demand_forecast df
        WHERE df.forecast_run_id = p_forecast_run_id AND df.warehouse_id = p_warehouse_id AND df.part_id = p_part_id
    ), maint AS (
        SELECT coalesce(sum(greatest(l.qty_required - l.qty_issued - coalesce(r.held, 0), 0)), 0) AS qty
        FROM fleet.service_order_line l
        JOIN fleet.service_order s ON s.id = l.service_order_id
        LEFT JOIN LATERAL (SELECT sum(sr.quantity) AS held FROM inventory.stock_reservation sr
                           WHERE sr.service_order_line_id = l.id AND sr.status IN ('soft', 'firm')) r ON true
        WHERE s.warehouse_id = p_warehouse_id AND l.part_id = p_part_id
          AND s.status IN ('draft', 'parts_reserved', 'in_progress')
    ), lt AS (
        SELECT coalesce(p_lead_time_days,
                        (SELECT coalesce(min(sp.lead_time_days) FILTER (WHERE sp.is_preferred), min(sp.lead_time_days))
                         FROM procurement.supplier_part sp WHERE sp.part_id = p_part_id), 0) AS days
    ), pos AS (
        SELECT coalesce((SELECT b.available_qty FROM inventory.stock_balance b
                         WHERE b.warehouse_id = p_warehouse_id AND b.part_id = p_part_id), 0)            AS available,
               inventory.fn_in_transit_qty(p_warehouse_id, p_part_id)                                    AS in_transit,
               round(f.total, 3)                                                                         AS base,
               round(maint.qty, 3)                                                                       AS maintenance,
               round(f.weekly * lt.days / 7.0, 3)                                                        AS lead_time_buffer,
               coalesce((SELECT wp.safety_stock_qty FROM inventory.warehouse_part wp
                         WHERE wp.warehouse_id = p_warehouse_id AND wp.part_id = p_part_id), 0)          AS safety
        FROM f, maint, lt
    )
    SELECT available, in_transit, base, maintenance, lead_time_buffer, safety,
           available + in_transit - (base + maintenance + lead_time_buffer + safety)
    FROM pos
$$;

CREATE TEMP TABLE tmp_pos AS
SELECT wp.warehouse_id, wp.part_id, sp.*
FROM inventory.warehouse_part wp
JOIN mart.mv_demand_profile pr ON pr.warehouse_id = wp.warehouse_id AND pr.part_id = wp.part_id
CROSS JOIN LATERAL pg_temp.t001_stock_position(wp.warehouse_id, wp.part_id, :run_now, 1) sp
UNION
SELECT wp.warehouse_id, wp.part_id, sp.*
FROM inventory.warehouse_part wp JOIN catalog.part p ON p.id = wp.part_id,
     LATERAL pg_temp.t001_stock_position(wp.warehouse_id, wp.part_id, :run_now, 1) sp
WHERE p.oem_part_number = 'CP-4821';

-- Transfers: deficit at a hub, donor with surplus above safety + own forecast, cheapest route.
INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, donor_warehouse_id,
       base_demand_qty, maintenance_demand_qty, lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty,
       net_position_qty, recommended_qty, estimated_cost_eur, alternative_cost_eur)
SELECT :run_now, 'transfer', d.warehouse_id, d.part_id, dn.donor_id,
       d.base_demand_qty, d.maintenance_demand_qty, d.lead_time_buffer_qty, d.safety_stock_qty, d.available_qty, d.in_transit_qty,
       d.net_position_qty, ceil(-d.net_position_qty), dn.transport_cost_eur,
       round(ceil(-d.net_position_qty) * p.unit_cost * 0.20 + 230, 2)
FROM tmp_pos d
JOIN catalog.part p ON p.id = d.part_id
CROSS JOIN LATERAL (
    SELECT o.warehouse_id AS donor_id, r.transport_cost_eur
    FROM tmp_pos o
    JOIN inventory.warehouse_route r ON r.from_warehouse_id = o.warehouse_id AND r.to_warehouse_id = d.warehouse_id
    WHERE o.part_id = d.part_id AND o.warehouse_id <> d.warehouse_id
      AND o.available_qty - o.safety_stock_qty - o.base_demand_qty >= ceil(-d.net_position_qty)
    ORDER BY r.transport_cost_eur LIMIT 1) dn
WHERE d.net_position_qty < 0 AND d.available_qty + d.in_transit_qty < d.safety_stock_qty + d.base_demand_qty + d.maintenance_demand_qty
ORDER BY p.oem_part_number = 'CP-4821' DESC, (-d.net_position_qty * p.unit_cost) DESC   -- UC01 case always included
LIMIT 60;

-- Purchases: no donor available -> preferred supplier, quantity rounded to MOQ / pack size.
INSERT INTO forecast.recommendation (forecast_run_id, kind, warehouse_id, part_id, supplier_id,
       base_demand_qty, maintenance_demand_qty, lead_time_buffer_qty, safety_stock_qty, available_qty, in_transit_qty,
       net_position_qty, recommended_qty, estimated_cost_eur)
SELECT :run_now, 'purchase', x.warehouse_id, x.part_id, sp.supplier_id,
       x.base_demand_qty, x.maintenance_demand_qty, x.lead_time_buffer_qty, x.safety_stock_qty, x.available_qty, x.in_transit_qty,
       x.net_position_qty, q.qty, round(q.qty * pr.unit_price, 2)
FROM (SELECT d.warehouse_id, d.part_id, s.*
      FROM tmp_pos d
      CROSS JOIN LATERAL pg_temp.t001_stock_position(d.warehouse_id, d.part_id, :run_now, NULL) s
      WHERE d.net_position_qty < 0
        AND NOT EXISTS (SELECT 1 FROM forecast.recommendation r
                        WHERE r.forecast_run_id = :run_now AND r.warehouse_id = d.warehouse_id AND r.part_id = d.part_id)) x
JOIN procurement.supplier_part sp ON sp.part_id = x.part_id AND sp.is_preferred
CROSS JOIN LATERAL procurement.price_at(sp.id, current_date) pr
CROSS JOIN LATERAL (SELECT ceil(greatest(-x.net_position_qty, sp.moq) / sp.pack_size) * sp.pack_size AS qty) q
WHERE x.net_position_qty < 0
ORDER BY (-x.net_position_qty * pr.unit_price) DESC
LIMIT 60;

-- A decision on a recommendation with its effect in Inventory and Procurement in one step, as the transitional
-- forecast.decide_recommendation did before decisions became events (PR 8i, #14): the demo loads every module directly; the
-- application decides through POST /recommendations/{id}/accept|override|reject and the TransferRequested and
-- PurchaseRequested consumers.
CREATE FUNCTION pg_temp.t001_decide(p_recommendation_id bigint, p_decision text, p_final_qty numeric DEFAULT NULL, p_reason text DEFAULT NULL)
RETURNS bigint LANGUAGE plpgsql AS $$
DECLARE
    v_user   uuid := util.require_permission('Forecasting.Recommendation.Decide');
    v_rec    forecast.recommendation;
    v_qty    numeric;
    v_status forecast.recommendation_status;
    v_doc    bigint;
BEGIN
    SELECT * INTO v_rec FROM forecast.recommendation WHERE id = p_recommendation_id FOR UPDATE;
    PERFORM set_config('app.reason', coalesce(p_reason, ''), true);
    IF p_decision = 'reject' THEN
        UPDATE forecast.recommendation SET status = 'rejected', decided_by = v_user, decided_at = now(), decision_reason = p_reason
         WHERE id = p_recommendation_id;
        RETURN NULL;
    END IF;
    v_qty    := CASE WHEN p_decision = 'accept' THEN v_rec.recommended_qty ELSE p_final_qty END;
    v_status := CASE WHEN p_decision = 'accept' THEN 'accepted' ELSE 'overridden' END;
    IF v_rec.kind = 'transfer' THEN
        INSERT INTO inventory.transfer_order (from_warehouse_id, to_warehouse_id, requested_by, recommendation_id)
        VALUES (v_rec.donor_warehouse_id, v_rec.warehouse_id, v_user, v_rec.id) RETURNING id INTO v_doc;
        INSERT INTO inventory.transfer_order_line (transfer_order_id, part_id, quantity, proposed_qty, override_reason)
        VALUES (v_doc, v_rec.part_id, v_qty, v_rec.recommended_qty, CASE WHEN v_status = 'overridden' THEN p_reason END);
        PERFORM inventory.approve_transfer(v_doc);
        UPDATE forecast.recommendation
           SET status = v_status, final_qty = v_qty, decided_by = v_user, decided_at = now(), decision_reason = p_reason, transfer_order_id = v_doc
         WHERE id = p_recommendation_id;
    ELSE
        SELECT id INTO v_doc FROM procurement.purchase_order
        WHERE supplier_id = v_rec.supplier_id AND warehouse_id = v_rec.warehouse_id AND status = 'draft' AND NOT is_urgent
        ORDER BY created_at LIMIT 1 FOR UPDATE;
        IF v_doc IS NULL THEN
            INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
            VALUES (v_rec.supplier_id, v_rec.warehouse_id, v_user) RETURNING id INTO v_doc;
        END IF;
        INSERT INTO procurement.purchase_order_line AS l (purchase_order_id, part_id, quantity, proposed_qty, override_reason)
        VALUES (v_doc, v_rec.part_id, v_qty, v_rec.recommended_qty, CASE WHEN v_status = 'overridden' THEN p_reason END)
        ON CONFLICT (purchase_order_id, part_id) DO UPDATE
            SET quantity        = l.quantity + EXCLUDED.quantity,
                proposed_qty    = coalesce(l.proposed_qty, 0) + EXCLUDED.proposed_qty,
                override_reason = coalesce(EXCLUDED.override_reason, l.override_reason);
        INSERT INTO procurement.purchase_request (recommendation_id, purchase_order_id) VALUES (v_rec.id, v_doc);
        UPDATE forecast.recommendation
           SET status = v_status, final_qty = v_qty, decided_by = v_user, decided_at = now(), decision_reason = p_reason, purchase_order_id = v_doc
         WHERE id = p_recommendation_id;
    END IF;
    RETURN v_doc;
END $$;

-- Decisions by brand managers / planner: ~80 % accepted, overrides with reason, rejections; some left open.
DO $$
DECLARE
    r       record;
    v_i     integer := 0;
    v_pack  numeric;
BEGIN
    FOR r IN SELECT rc.id, rc.kind, rc.recommended_qty, rc.part_id, rc.supplier_id,
                    (SELECT oem_part_number FROM catalog.part WHERE id = rc.part_id) AS oem,
                    (SELECT b.code FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id WHERE p.id = rc.part_id) AS brand
             FROM forecast.recommendation rc ORDER BY rc.id LOOP
        v_i := v_i + 1;
        -- The manager of the part's brand decides most of them, the planner (any brand) the rest: brand scope is checked
        -- in the database too since #53, so a brand manager never decides for another brand.
        PERFORM pg_temp.t001_act_as((CASE WHEN v_i % 3 <> 2 AND r.brand IN ('CLAAS', 'LEMKEN') THEN '00000000-0000-4000-8000-000000000001'
                                          WHEN v_i % 3 <> 2 AND r.brand IN ('JD', 'VAD') THEN '00000000-0000-4000-8000-000000000002'
                                          ELSE '00000000-0000-4000-8000-000000000009' END)::uuid);
        BEGIN
            IF r.oem = 'CP-4821' THEN
                PERFORM pg_temp.t001_act_as('00000000-0000-4000-8000-000000000001');   -- Tomas, UC01 step 10
                PERFORM pg_temp.t001_decide(r.id, 'accept');
            ELSIF v_i % 10 = 7 THEN
                CONTINUE;                                                              -- stays open
            ELSIF v_i % 17 = 3 THEN
                PERFORM pg_temp.t001_decide(r.id, 'reject', NULL, 'Customer cancelled the overhaul; demand will not materialise');
            ELSIF v_i % 9 = 4 THEN
                IF r.kind = 'purchase' THEN
                    SELECT pack_size INTO v_pack FROM procurement.supplier_part WHERE supplier_id = r.supplier_id AND part_id = r.part_id;
                    PERFORM pg_temp.t001_decide(r.id, 'override', r.recommended_qty + v_pack,
                                                           'Accelerated field operations expected (rain forecast), UC01 A2');
                ELSIF r.recommended_qty > 1 THEN
                    PERFORM pg_temp.t001_decide(r.id, 'override', r.recommended_qty - 1,
                                                           'One unit will be covered by a customer return');
                ELSE
                    PERFORM pg_temp.t001_decide(r.id, 'accept');
                END IF;
            ELSE
                PERFORM pg_temp.t001_decide(r.id, 'accept');
            END IF;
        EXCEPTION WHEN sqlstate 'SS201' OR sqlstate 'SS200' THEN
            NULL;     -- donor already used by an earlier transfer of the same SKU: left open for the next run
        END;
    END LOOP;
END $$;

-- UC01 step 11 + US11: Eglė dispatches from Klaipėda, Lukas receives in Panevėžys.
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000006');
SELECT inventory.dispatch_transfer(t.id) FROM inventory.transfer_order t
JOIN inventory.warehouse w ON w.id = t.from_warehouse_id WHERE w.code = 'KLP' AND t.status = 'approved' ORDER BY t.id;
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000007');
SELECT inventory.receive_transfer(t.id) FROM inventory.transfer_order t
JOIN inventory.warehouse w ON w.id = t.to_warehouse_id WHERE w.code = 'PNV' AND t.status = 'dispatched' ORDER BY t.id;
-- Admin dispatches a few other approved transfers (they stay "in transit").
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000011');
SELECT inventory.dispatch_transfer(t.id) FROM inventory.transfer_order t WHERE t.status = 'approved' AND t.id % 2 = 0 ORDER BY t.id;


-- The draft orders the purchase decisions filled: submitted and approved as T001 does for its own drafts, then Inventory's
-- expected receipts of the released ones, as the consumer of PurchaseOrderReleased does.
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000009');
SELECT procurement.submit_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'draft' AND po.id % 2 = 1 AND EXISTS (SELECT 1 FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id)
ORDER BY po.id;
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000010');
SELECT procurement.approve_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'pending_approval' AND NOT po.is_urgent AND po.id % 3 <> 0 ORDER BY po.id;
SELECT inventory.apply_purchase_order_released(now(), po.id, po.number, po.supplier_id, po.warehouse_id, po.expected_arrival_date,
                                               po.revision, array_agg(l.id ORDER BY l.part_id), array_agg(l.part_id ORDER BY l.part_id),
                                               array_agg(l.quantity - l.received_qty ORDER BY l.part_id))
FROM procurement.purchase_order po JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
WHERE po.status IN ('approved', 'exported', 'partially_received')
  AND NOT EXISTS (SELECT 1 FROM inventory.expected_receipt e WHERE e.purchase_order_id = po.id)
GROUP BY po.id
ORDER BY po.id;

SELECT pg_temp.t001_act_as(NULL);
CALL mart.refresh_all();
COMMIT;
