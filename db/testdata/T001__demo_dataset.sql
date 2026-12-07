-- =============================================================================
-- T001 — Synthetic demo / test dataset (deterministic: setseed)
-- -----------------------------------------------------------------------------
-- NOT a migration: loaded only into dev / test / demo databases:
--   psql ... -v parts=2000 -f db/testdata/T001__demo_dataset.sql
--
-- All data are synthetic (BA 2.8: no data of real companies or persons).
-- Distributional assumptions (documented for the diploma, see docs/database):
--   * 7 hubs, :parts SKUs (default 2,000; 20,000 for load tests), 8 brands
--   * each SKU stocked at Vilnius + every other hub with p = 0.45
--   * weekly demand occurrence p = 1 - exp(-lambda * seasonal_weight),
--     lambda = 0.01 + 1.2 * U^3  -> about 75 % zero weeks (finding F1: 74.8 %)
--   * demand size geometric; oils in 20-litre packs
--   * seasonal weights from ref.agro_calendar_week (peaks Feb-Mar, Jul-Sep)
--   * 104 weeks of ERP history are imported through raw -> staging -> core
--   * go-live = Monday two weeks before today; live operations after go-live
--     run through the same SQL functions the API uses.
-- Demo users log in with the demo password documented in .env.example
-- (SMARTSPARE_DEMO_USER_PASSWORD); only its real ASP.NET Core Identity V3
-- hashes are stored here. Demo environments only.
-- =============================================================================
\set ON_ERROR_STOP on
\if :{?parts}
\else
    \set parts 2000
\endif

SET ROLE smartspare_owner;
SET search_path = public;
SET client_min_messages = warning;

BEGIN;
SELECT setseed(0.2026);
SELECT set_config('app.pseudonym_key', 'demo-only-pseudonym-key-0123456789', false);

-- Dates relative to today, so the demo always looks "current".
SELECT (date_trunc('week', current_date) - interval '2 weeks')::date AS go_live \gset
SELECT (:'go_live'::date - 7 * 104)                                   AS hist_start \gset

-- ---------------------------------------------------------------------------
-- 1. Employees, positions and user accounts (personas from BA 2.2.1: Tomas, Mantas)
-- ---------------------------------------------------------------------------
-- Employees are the single source of who is who (ADR 0026): every account belongs to an employee, and its
-- roles come from the employee's position (the standard positions are seeded by the Identity migration
-- Organisation). Not every employee has an account. The demo users' employees keep the users' ids.
INSERT INTO iam.position (code, name, description) VALUES
    ('ACCOUNTANT',       'Accountant',       'Books supplier invoices; no SmartSpare roles.'),
    ('WORKSHOP_FOREMAN', 'Workshop foreman', 'Leads the workshop at a hub and services machines.');
INSERT INTO iam.position_role (position_id, role_id)
SELECT p.id, r.id FROM iam.position p, iam.role r WHERE p.code = 'WORKSHOP_FOREMAN' AND r.code = 'SERVICE_ENGINEER' ORDER BY 1, 2;

INSERT INTO iam.employee (id, code, full_name, email, phone, position_id, hired_on)
SELECT e.id::uuid, e.code, e.fn, e.email, e.ph, p.id, e.hired::date
FROM (VALUES
 ('00000000-0000-4000-8000-000000000001','E0001','Tomas Radzevičius','tomas.radzevicius@dealer.example','+370 612 10001','BRAND_MANAGER','2019-04-01'),
 ('00000000-0000-4000-8000-000000000002','E0002','Rasa Kazlauskienė','rasa.kazlauskiene@dealer.example','+370 612 10002','BRAND_MANAGER','2020-02-17'),
 ('00000000-0000-4000-8000-000000000003','E0003','Darius Petraitis','darius.petraitis@dealer.example','+370 612 10003','COMMERCIAL_DIRECTOR','2016-09-01'),
 ('00000000-0000-4000-8000-000000000004','E0004','Mantas Petrauskas','mantas.petrauskas@dealer.example','+370 612 10004','SERVICE_ENGINEER','2021-03-15'),
 ('00000000-0000-4000-8000-000000000005','E0005','Jonas Balčiūnas','jonas.balciunas@dealer.example','+370 612 10005','SERVICE_ENGINEER','2018-06-04'),
 ('00000000-0000-4000-8000-000000000006','E0006','Eglė Stankevičiūtė','egle.stankeviciute@dealer.example','+370 612 10006','WAREHOUSE_KEEPER','2022-01-10'),
 ('00000000-0000-4000-8000-000000000007','E0007','Lukas Vaitkus','lukas.vaitkus@dealer.example','+370 612 10007','WAREHOUSE_KEEPER','2020-11-02'),
 ('00000000-0000-4000-8000-000000000008','E0008','Rūta Jankauskaitė','ruta.jankauskaite@dealer.example','+370 612 10008','WAREHOUSE_KEEPER','2023-05-22'),
 ('00000000-0000-4000-8000-000000000009','E0009','Ignas Žukauskas','ignas.zukauskas@dealer.example','+370 612 10009','INVENTORY_PLANNER','2019-08-19'),
 ('00000000-0000-4000-8000-000000000010','E0010','Vida Mockutė','vida.mockute@dealer.example','+370 612 10010','MANAGING_DIRECTOR','2012-01-02'),
 ('00000000-0000-4000-8000-000000000011','E0011','SmartSpare Administrator','admin.smartspare@dealer.example',NULL,'SYSTEM_ADMINISTRATOR','2024-01-08'),
 ('00000000-0000-4000-8000-000000000012','E0012','Paulius Urbonas','paulius.urbonas@dealer.example','+370 612 10012','SERVICE_ENGINEER','2017-03-01'),
 -- Emergency access (ADR 0028): the locked Superadministrator position; password from the superadmin-password parameter.
 ('00000000-0000-4000-8000-000000000013','E0013','SmartSpare Superadministrator','superadmin.smartspare@dealer.example',NULL,'SUPERADMINISTRATOR','2024-01-08'),
 -- Employees without an account: not everyone works in SmartSpare.
 ('00000000-0000-4000-8000-000000000101','E0101','Ona Žilinskienė','ona.zilinskiene@dealer.example',NULL,'ACCOUNTANT','2015-02-02'),
 ('00000000-0000-4000-8000-000000000102','E0102','Marius Kairys',NULL,'+370 612 10102','WORKSHOP_FOREMAN','2014-07-14'),
 ('00000000-0000-4000-8000-000000000103','E0103','Giedrius Navickas',NULL,'+370 612 10103','SERVICE_ENGINEER','2024-09-02'),
 ('00000000-0000-4000-8000-000000000104','E0104','Laura Sabaliauskienė','laura.sabaliauskiene@dealer.example',NULL,'WAREHOUSE_KEEPER','2025-04-07'),
 ('00000000-0000-4000-8000-000000000105','E0105','Tadas Urbonavičius',NULL,NULL,'WAREHOUSE_KEEPER','2025-10-01'),
 ('00000000-0000-4000-8000-000000000106','E0106','Simona Jurgaitytė','simona.jurgaityte@dealer.example',NULL,'INVENTORY_PLANNER','2026-06-01'),
 ('00000000-0000-4000-8000-000000000107','E0107','Arūnas Butkus',NULL,'+370 612 10107','WORKSHOP_FOREMAN','2011-03-21'),
 ('00000000-0000-4000-8000-000000000108','E0108','Rimantė Kavaliauskaitė','rimante.kavaliauskaite@dealer.example',NULL,'ACCOUNTANT','2021-10-11')
) AS e (id, code, fn, email, ph, position, hired)
JOIN iam.position p ON p.code = e.position ORDER BY 1, 2, 3, 4, 5, 6, 7;

INSERT INTO iam.app_user (id, employee_id, user_name, password_hash, is_active)
SELECT u.id::uuid, u.id::uuid, u.un,
       -- No password hashes in Git (#7): a random placeholder with a valid ASP.NET Core Identity V3 header
       -- (marker 0x01, PRF HMAC-SHA512, 220,000 iterations, salt length 16) and random salt + subkey, so the
       -- format CHECK and the header test pass but no password verifies. MigrationRunner set-demo-passwords
       -- then stores real hashes of SMARTSPARE_DEMO_USER_PASSWORD (db/scripts/load_testdata.sh runs both).
       translate(encode('\x010000000200035b6000000010'::bytea || gen_random_bytes(48), 'base64'), E'\n', ''),
       u.act
FROM (VALUES
 ('00000000-0000-4000-8000-000000000001','tomas.radzevicius','Tomas Radzevičius','+370 612 10001',NULL,true),
 ('00000000-0000-4000-8000-000000000002','rasa.kazlauskiene','Rasa Kazlauskienė','+370 612 10002',NULL,true),
 ('00000000-0000-4000-8000-000000000003','darius.petraitis','Darius Petraitis','+370 612 10003',NULL,true),
 ('00000000-0000-4000-8000-000000000004','mantas.petrauskas','Mantas Petrauskas','+370 612 10004','PNV',true),
 ('00000000-0000-4000-8000-000000000005','jonas.balciunas','Jonas Balčiūnas','+370 612 10005','KNS',true),
 ('00000000-0000-4000-8000-000000000006','egle.stankeviciute','Eglė Stankevičiūtė','+370 612 10006','KLP',true),
 ('00000000-0000-4000-8000-000000000007','lukas.vaitkus','Lukas Vaitkus','+370 612 10007','PNV',true),
 ('00000000-0000-4000-8000-000000000008','ruta.jankauskaite','Rūta Jankauskaitė','+370 612 10008','VLN',true),
 ('00000000-0000-4000-8000-000000000009','ignas.zukauskas','Ignas Žukauskas','+370 612 10009',NULL,true),
 ('00000000-0000-4000-8000-000000000010','vida.mockute','Vida Mockutė','+370 612 10010',NULL,true),
 ('00000000-0000-4000-8000-000000000011','admin.smartspare','SmartSpare Administrator',NULL,NULL,true),
 ('00000000-0000-4000-8000-000000000012','paulius.urbonas','Paulius Urbonas','+370 612 10012','KNS',true),
 ('00000000-0000-4000-8000-000000000013','superadmin.smartspare','SmartSpare Superadministrator',NULL,NULL,true)
) AS u (id, un, fn, ph, wh, act) ORDER BY 1, 3;

-- Responsible employees (ADR 0026): who manages which brand and who keeps or is based at which hub. They give the
-- demo users their brand scope and hubs; the rest are assignments without rights. Identity's
-- projection (fed by ResponsibilitiesChanged) is filled as if the events had been delivered.
INSERT INTO catalog.brand_responsible (brand_id, employee_id, record_kind, assignment_role)
SELECT b.id, x.emp::uuid, 'brand', x.role
FROM (VALUES ('00000000-0000-4000-8000-000000000001','CLAAS','BRAND_MANAGER'), ('00000000-0000-4000-8000-000000000001','LEMKEN','BRAND_MANAGER'),
             ('00000000-0000-4000-8000-000000000002','JD','BRAND_MANAGER'), ('00000000-0000-4000-8000-000000000002','VAD','BRAND_MANAGER'),
             ('00000000-0000-4000-8000-000000000003','FENDT','BRAND_MANAGER'), ('00000000-0000-4000-8000-000000000003','MF','BRAND_MANAGER'),
             ('00000000-0000-4000-8000-000000000003','CASE','BRAND_MANAGER'), ('00000000-0000-4000-8000-000000000003','NH','BRAND_MANAGER'),
             ('00000000-0000-4000-8000-000000000106','JD','PRODUCT_SPECIALIST')) AS x (emp, brand, role)
JOIN catalog.brand b ON b.code = x.brand ORDER BY 1, 2, 4;

INSERT INTO inventory.warehouse_responsible (warehouse_id, employee_id, record_kind, assignment_role)
SELECT w.id, x.emp::uuid, 'warehouse', x.role
FROM (VALUES ('00000000-0000-4000-8000-000000000004','PNV','SERVICE_BASE'), ('00000000-0000-4000-8000-000000000005','KNS','SERVICE_BASE'),
             ('00000000-0000-4000-8000-000000000006','KLP','KEEPER'), ('00000000-0000-4000-8000-000000000007','PNV','KEEPER'),
             ('00000000-0000-4000-8000-000000000008','VLN','KEEPER'), ('00000000-0000-4000-8000-000000000104','UTN','KEEPER'),
             ('00000000-0000-4000-8000-000000000105','MRJ','KEEPER'), ('00000000-0000-4000-8000-000000000102','KNS','HUB_MANAGER'),
             ('00000000-0000-4000-8000-000000000107','SIA','SERVICE_BASE')) AS x (emp, hub, role)
JOIN inventory.warehouse w ON w.code = x.hub ORDER BY 1, 2, 4;

INSERT INTO iam.employee_responsibility (record_kind, record_id, employee_id, assignment_role)
SELECT 'brand', r.brand_id, r.employee_id, r.assignment_role
FROM catalog.brand_responsible r JOIN ref.assignment_role ar ON ar.record_kind = 'brand' AND ar.code = r.assignment_role AND ar.grants_scope
UNION ALL
SELECT 'warehouse', r.warehouse_id, r.employee_id, r.assignment_role
FROM inventory.warehouse_responsible r JOIN ref.assignment_role ar ON ar.record_kind = 'warehouse' AND ar.code = r.assignment_role AND ar.grants_scope ORDER BY 2, 3, 4;
INSERT INTO iam.responsibility_source (record_kind, record_id, source_occurred_at)
SELECT DISTINCT record_kind, record_id, now() FROM iam.employee_responsibility ORDER BY 1, 2, 3;

-- ---------------------------------------------------------------------------
-- 2. Suppliers
-- ---------------------------------------------------------------------------
INSERT INTO procurement.supplier (code, name, country_code, order_email, default_lead_time_days) VALUES
    ('CLAAS-PL',  'CLAAS Parts Logistics (demo)',      'DE', 'orders@claas-parts.example',    28),
    ('JD-PD',     'John Deere Parts Distribution (demo)','DE','orders@jd-parts.example',       35),
    ('AGCO-PD',   'AGCO Parts Division (demo)',        'DE', 'orders@agco-parts.example',     30),
    ('LEMKEN-SP', 'Lemken Service Parts (demo)',       'DE', 'orders@lemken-parts.example',   21),
    ('VAD-SP',    'Väderstad Spare Parts (demo)',      'SE', 'orders@vaderstad-parts.example',21),
    ('CNH-PD',    'CNH Industrial Parts (demo)',       'IT', 'orders@cnh-parts.example',      42),
    ('BALTIC-AP', 'Baltic Agro Parts UAB (demo)',      'LT', 'orders@baltic-agro.example',     7);

CREATE TEMP TABLE tmp_brand_supplier AS
SELECT b.id AS brand_id, s.id AS supplier_id, s.default_lead_time_days AS lead
FROM (VALUES ('CLAAS','CLAAS-PL'), ('JD','JD-PD'), ('FENDT','AGCO-PD'), ('MF','AGCO-PD'),
             ('LEMKEN','LEMKEN-SP'), ('VAD','VAD-SP'), ('CASE','CNH-PD'), ('NH','CNH-PD')) AS m (brand, supplier)
JOIN catalog.brand b ON b.code = m.brand
JOIN procurement.supplier s ON s.code = m.supplier;

-- ---------------------------------------------------------------------------
-- 3. Parts catalogue — loaded through the CSV pipeline (raw -> staging -> core)
-- ---------------------------------------------------------------------------
CREATE TEMP TABLE tmp_leaf AS
SELECT id, code, name, row_number() OVER (ORDER BY id) AS rn
FROM ref.part_category WHERE parent_id IS NOT NULL;

INSERT INTO raw.import_batch (source, file_name, file_sha256, uploaded_by)
VALUES ('part_catalog', 'erp_parts_catalogue_export.csv', encode(sha256('demo-catalogue-v1'::bytea), 'hex'),
        '00000000-0000-4000-8000-000000000009') RETURNING id AS cat_batch \gset

INSERT INTO raw.part_catalog_row (import_batch_id, line_no, brand_code, oem_part_number, description,
                                  category_code, uom_code, weight_kg, unit_cost, condition_based)
SELECT :cat_batch, row_number() OVER (ORDER BY x.g),
       x.brand_code,
       CASE x.brand_code
            WHEN 'CLAAS'  THEN lpad((7000000 + x.g)::text, 10, '0')
            WHEN 'JD'     THEN 'RE' || (500000 + x.g)
            WHEN 'FENDT'  THEN 'F' || lpad(x.g::text, 6, '0') || '.010'
            WHEN 'MF'     THEN 'V' || (836000000 + x.g)
            WHEN 'LEMKEN' THEN lpad((3370000 + x.g)::text, 7, '0')
            WHEN 'VAD'    THEN (400000 + x.g)::text
            WHEN 'CASE'   THEN (84000000 + x.g)::text
            ELSE               (87300000 + x.g)::text END,
       c.name || ' - ' || x.variant,
       c.code,
       CASE WHEN c.code IN ('ENGINE_OIL', 'TRANS_OIL') THEN 'L' WHEN c.code = 'GREASE' THEN 'KG' ELSE 'PCS' END,
       to_char(round((0.1 + x.r_weight * 12)::numeric, 3), 'FM9990.000'),
       to_char(CASE WHEN c.code IN ('ENGINE_OIL', 'TRANS_OIL') THEN round((3.5 + x.r_cost * 5)::numeric, 2)
                    ELSE round(exp(ln(8) + x.r_cost * ln(80))::numeric, 2) END, 'FM9999990.00'),
       CASE WHEN c.code IN ('AIR_FILTER', 'CAB_FILTER') THEN 'yes' ELSE 'no' END
FROM (SELECT g,
             (ARRAY['CLAAS','CLAAS','JD','JD','JD','FENDT','MF','MF','LEMKEN','VAD','CASE','NH'])[1 + floor(random() * 12)::int] AS brand_code,
             1 + floor(random() * 23)::int AS leaf_rn,
             (ARRAY['standard','heavy duty','series A','series B','premium','kit'])[1 + floor(random() * 6)::int] AS variant,
             random() AS r_weight, random() AS r_cost
      FROM generate_series(1, :parts) AS g ORDER BY g) x
JOIN tmp_leaf c ON c.rn = x.leaf_rn ORDER BY 1, 2;

-- Named parts for the BA scenarios (UC01: straw chopper blade CP-4821; UC02: Lexion 500 h kit)
-- and standard service-kit parts for every tractor/combine brand.
INSERT INTO raw.part_catalog_row (import_batch_id, line_no, brand_code, oem_part_number, description, category_code, uom_code, weight_kg, unit_cost, condition_based)
SELECT :cat_batch, :parts + row_number() OVER (), b, oem, d, c, u, w, cost, 'no'
FROM (VALUES
  ('CLAAS','CP-4821',   'Heavy-duty straw chopper blade',       'CHOPPER_BLADES','PCS','0.850','38.50'),
  ('CLAAS','0011534571','Engine oil filter LEXION 8000/7000',   'OIL_FILTER','PCS','0.900','42.10'),
  ('CLAAS','0011534580','Primary fuel filter LEXION',           'FUEL_FILTER','PCS','0.600','36.80'),
  ('CLAAS','0011534592','Hydraulic return filter LEXION',       'HYD_FILTER','PCS','1.100','58.40'),
  ('CLAAS','0006673220','Drive belt threshing drum LEXION',     'BELTS','PCS','4.200','186.00'),
  ('CLAAS','0001970050','Engine oil 15W-40 CLAAS AGRIMOT',      'ENGINE_OIL','L','0.900','6.20'),
  ('CLAAS','0001970120','Transmission oil CLAAS AGRIGEAR',      'TRANS_OIL','L','0.900','7.40'),
  ('JD','RE900001','Engine oil filter 6R/8R',                   'OIL_FILTER','PCS','0.800','39.90'),
  ('JD','RE900002','Fuel filter 6R/8R',                         'FUEL_FILTER','PCS','0.500','44.20'),
  ('JD','RE900003','Hydraulic/transmission filter 6R/8R',       'HYD_FILTER','PCS','1.300','71.30'),
  ('JD','RE900004','Engine oil Plus-50 II 15W-40',              'ENGINE_OIL','L','0.900','7.10'),
  ('JD','RE900005','Transmission oil Hy-Gard',                  'TRANS_OIL','L','0.900','6.80'),
  ('FENDT','F900001.010','Engine oil filter Vario',             'OIL_FILTER','PCS','0.800','45.60'),
  ('FENDT','F900002.010','Fuel filter Vario',                   'FUEL_FILTER','PCS','0.500','49.90'),
  ('FENDT','F900003.010','Hydraulic filter Vario',              'HYD_FILTER','PCS','1.200','83.00'),
  ('FENDT','F900004.010','Engine oil 10W-40 Vario',             'ENGINE_OIL','L','0.900','7.60'),
  ('FENDT','F900005.010','Transmission oil Vario ATF',          'TRANS_OIL','L','0.900','8.10'),
  ('MF','V900000001','Engine oil filter 7S/8S',                 'OIL_FILTER','PCS','0.800','34.40'),
  ('MF','V900000002','Fuel filter 7S/8S',                       'FUEL_FILTER','PCS','0.500','37.20'),
  ('MF','V900000003','Hydraulic filter 7S/8S',                  'HYD_FILTER','PCS','1.200','66.10'),
  ('MF','V900000004','Engine oil 15W-40 AGCO',                  'ENGINE_OIL','L','0.900','6.40'),
  ('MF','V900000005','Transmission oil AGCO Powerfluid',        'TRANS_OIL','L','0.900','6.90'),
  ('CASE','90000001','Engine oil filter Magnum',                'OIL_FILTER','PCS','0.800','41.00'),
  ('CASE','90000002','Fuel filter Magnum',                      'FUEL_FILTER','PCS','0.500','46.50'),
  ('CASE','90000003','Hydraulic filter Magnum',                 'HYD_FILTER','PCS','1.300','79.80'),
  ('CASE','90000004','Engine oil 15W-40 CNH',                   'ENGINE_OIL','L','0.900','6.70'),
  ('CASE','90000005','Transmission oil CNH Hydraulic',          'TRANS_OIL','L','0.900','7.00'),
  ('NH','91000001','Engine oil filter CR/T7',                   'OIL_FILTER','PCS','0.800','40.20'),
  ('NH','91000002','Fuel filter CR/T7',                         'FUEL_FILTER','PCS','0.500','45.10'),
  ('NH','91000003','Hydraulic filter CR/T7',                    'HYD_FILTER','PCS','1.300','77.40'),
  ('NH','91000004','Engine oil 15W-40 CNH',                     'ENGINE_OIL','L','0.900','6.70'),
  ('NH','91000005','Transmission oil CNH',                      'TRANS_OIL','L','0.900','7.00')
) AS t (b, oem, d, c, u, w, cost) ORDER BY 1, 2, 3, 4, 5, 6, 7, 8, 9;

UPDATE raw.import_batch SET total_rows = (SELECT count(*) FROM raw.part_catalog_row WHERE import_batch_id = :cat_batch) WHERE id = :cat_batch;
SELECT status, message FROM staging.process_batch(:cat_batch);

-- Supplier conditions: OEM supplier (preferred) for every part, aftermarket for ~30 %.
INSERT INTO procurement.supplier_part (supplier_id, part_id, supplier_part_number, moq, pack_size, lead_time_days, is_preferred)
SELECT bs.supplier_id, p.id, p.oem_part_number,
       CASE WHEN u.code = 'L' THEN 20 WHEN p.unit_cost < 20 THEN 10 WHEN p.unit_cost < 60 THEN 2 ELSE 1 END,
       CASE WHEN u.code = 'L' THEN 20 WHEN p.unit_cost < 20 THEN 5  WHEN p.unit_cost < 60 THEN 2 ELSE 1 END,
       bs.lead + (p.id % 15)::int, true
FROM catalog.part p
JOIN ref.unit_of_measure u ON u.id = p.uom_id
JOIN tmp_brand_supplier bs ON bs.brand_id = p.brand_id ORDER BY 1, 2, 3, 4, 5, 6, 7;

INSERT INTO procurement.supplier_part (supplier_id, part_id, supplier_part_number, moq, pack_size, lead_time_days, is_preferred)
SELECT s.id, p.id, 'BAP-' || p.id, CASE WHEN u.code = 'L' THEN 200 ELSE 5 END, CASE WHEN u.code = 'L' THEN 20 ELSE 5 END, 7 + (p.id % 7)::int, false
FROM catalog.part p
JOIN ref.unit_of_measure u ON u.id = p.uom_id
CROSS JOIN procurement.supplier s
WHERE s.code = 'BALTIC-AP' AND p.id % 10 < 3 ORDER BY 1, 2, 3, 4, 5, 6, 7;

-- Price history (ADR 0030: append-only rows, the price at a date is the latest valid_from on or before it), in EUR:
-- +5 % from 1 January.
INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
SELECT sp.id, :'hist_start'::date, round(p.unit_cost * CASE WHEN sp.is_preferred THEN 0.95 ELSE 0.85 END, 2), 'EUR'
FROM procurement.supplier_part sp JOIN catalog.part p ON p.id = sp.part_id ORDER BY 1, 2, 3;
INSERT INTO procurement.supplier_price (supplier_part_id, valid_from, unit_price, currency_code)
SELECT sp.id, date_trunc('year', current_date)::date, round(p.unit_cost * CASE WHEN sp.is_preferred THEN 1.00 ELSE 0.90 END, 2), 'EUR'
FROM procurement.supplier_part sp JOIN catalog.part p ON p.id = sp.part_id ORDER BY 1, 2, 3;

-- Analogue link for a "new" SKU without history (US15): RE900001 supersedes an older JD oil filter (ADR 0027).
INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id, scaling_factor)
SELECT 'supersedes', (SELECT id FROM catalog.part WHERE oem_part_number = 'RE900001'),
       (SELECT min(p.id) FROM catalog.part p JOIN ref.part_category c ON c.id = p.category_id
        WHERE c.code = 'OIL_FILTER' AND p.brand_id = (SELECT id FROM catalog.brand WHERE code = 'JD') AND p.oem_part_number <> 'RE900001'),
       1.200 ORDER BY 2;

-- ---------------------------------------------------------------------------
-- 4. Stocking policy per hub (warehouse_part) and demand model per series
-- ---------------------------------------------------------------------------
INSERT INTO inventory.warehouse_part (warehouse_id, part_id, bin_location)
SELECT w.id, p.id, format('%s-%s-%s', w.code, chr(65 + (p.id % 20)::int), lpad((p.id % 99 + 1)::text, 2, '0'))
FROM catalog.part p CROSS JOIN inventory.warehouse w
WHERE w.code = 'VLN' OR random() < 0.45
   OR p.oem_part_number IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120')
   OR p.oem_part_number ~ '^(RE9000|F9000|V9000000|9000000|9100000)'
ORDER BY p.id, w.id;

CREATE TEMP TABLE tmp_series AS
SELECT wp.warehouse_id, wp.part_id, u.code AS uom,
       0.01 + 1.2 * power(random(), 3)                          AS lambda,
       0.3 + 2.5 * random()                                     AS size_scale,
       random() < 0.10                                          AS dead
FROM inventory.warehouse_part wp
JOIN catalog.part p ON p.id = wp.part_id
JOIN ref.unit_of_measure u ON u.id = p.uom_id
ORDER BY wp.warehouse_id, wp.part_id;
-- ~10 % of series stop selling a year before go-live -> realistic dead stock (BA: 14-17 %).

-- The demo story (STAGE_8_PLAN section 8, PR 8k1). Everything below is derived from part ids, categories and hubs, never
-- from random(): the random sequence, and with it every other series, ids and quantities, stays as it was.
-- Item 1: four seasonal profiles by part category, by ISO week.
CREATE TEMP TABLE tmp_season_profile (profile text PRIMARY KEY, first_week int NOT NULL, last_week int NOT NULL);
INSERT INTO tmp_season_profile VALUES
    ('Winter workshop overhaul', 1, 9), ('Spring sowing and tillage', 10, 19), ('Harvest', 26, 35), ('Autumn tillage', 36, 44);
CREATE TEMP TABLE tmp_category_profile (category_code text PRIMARY KEY, profile text NOT NULL REFERENCES tmp_season_profile);
INSERT INTO tmp_category_profile VALUES
    ('BELTS', 'Winter workshop overhaul'), ('BEARINGS', 'Winter workshop overhaul'), ('SEALS', 'Winter workshop overhaul'),
    ('TINES', 'Spring sowing and tillage'), ('COULTERS', 'Spring sowing and tillage'), ('METERING', 'Spring sowing and tillage'),
    ('CHOPPER_BLADES', 'Harvest'), ('KNIVES', 'Harvest'), ('RASP_BARS', 'Harvest'),
    ('SHARES', 'Autumn tillage'), ('DISCS', 'Autumn tillage');

-- Item 3: a CLAAS filter superseded 10 weeks before go-live by a new number (ADR 0027 chain): of the CLAAS filters outside
-- the named kits, the pair of one category sharing the most hubs; the lower id is the old number (94 weeks of history),
-- the higher the new one (10 weeks).
SELECT a.id AS story_old_part, b.id AS story_new_part
FROM catalog.part a
JOIN catalog.part b ON b.brand_id = a.brand_id AND b.category_id = a.category_id AND b.id > a.id
JOIN ref.part_category c ON c.id = a.category_id AND c.code LIKE '%FILTER'
CROSS JOIN LATERAL (SELECT count(*) AS shared FROM inventory.warehouse_part x JOIN inventory.warehouse_part y
                    ON y.warehouse_id = x.warehouse_id AND y.part_id = b.id WHERE x.part_id = a.id) h
WHERE a.brand_id = (SELECT id FROM catalog.brand WHERE code = 'CLAAS')
  AND a.oem_part_number NOT IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120') AND b.oem_part_number NOT IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120')
ORDER BY h.shared DESC, a.id, b.id LIMIT 1 \gset
-- Item 4: an OEM part and its aftermarket equivalent from Baltic AP, interchangeable with split demand: the CLAAS pair of
-- one category, one supplied by Baltic AP (the supplier conditions below) and one not, sharing the most hubs.
SELECT o.id AS story_oem_part, m.id AS story_aftermarket_part
FROM catalog.part o
JOIN catalog.part m ON m.brand_id = o.brand_id AND m.category_id = o.category_id AND m.id % 10 < 3
CROSS JOIN LATERAL (SELECT count(*) AS shared FROM inventory.warehouse_part x JOIN inventory.warehouse_part y
                    ON y.warehouse_id = x.warehouse_id AND y.part_id = m.id WHERE x.part_id = o.id) h
WHERE o.brand_id = (SELECT id FROM catalog.brand WHERE code = 'CLAAS') AND o.id % 10 >= 3
  AND o.uom_id <> (SELECT id FROM ref.unit_of_measure WHERE code = 'L')
  AND o.oem_part_number NOT IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120') AND m.oem_part_number NOT IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120')
  AND o.category_id NOT IN (SELECT category_id FROM catalog.part WHERE id = :story_old_part)
  AND (SELECT code FROM ref.part_category WHERE id = o.category_id) NOT IN (SELECT category_code FROM tmp_category_profile)
ORDER BY h.shared DESC, o.id, m.id LIMIT 1 \gset
UPDATE catalog.part SET description = left(description || ' (aftermarket, Baltic AP)', 200) WHERE id = :story_aftermarket_part;
INSERT INTO catalog.part_analogue (link_type, part_id, analogue_part_id, scaling_factor, valid_from, note)
VALUES ('supersedes', :story_new_part, :story_old_part, 1.000, :'go_live'::date - 70, 'New number from the manufacturer, demo story (8k)'),
       ('interchangeable', least(:story_oem_part, :story_aftermarket_part), greatest(:story_oem_part, :story_aftermarket_part),
        1.000, :'hist_start'::date, 'Aftermarket equivalent, demo story (8k)');
-- Item 1: about 6 % of the parts in a seasonal category are showcase parts (every eighth id, outside the named parts and
-- the pairs above): higher volume, lumpy to erratic (a weekly occurrence of 39-78 %), and 3-5 times the base in every
-- week of their profile, in place of the general agricultural calendar. Calendar and category features can learn the
-- peaks; MA(3) and SES lag behind them.
-- The series are rebuilt in their physical order rather than updated: the history below draws random() in the scan order
-- of tmp_series, and an UPDATE moves rows to the end of the table, which would change every other series.
CREATE TEMP TABLE tmp_series_story AS
SELECT s.warehouse_id, s.part_id, s.uom,
       CASE WHEN sc.part_id IS NOT NULL THEN 0.5 + (s.part_id % 5) * 0.25
            WHEN s.part_id IN (:story_old_part, :story_new_part, :story_oem_part, :story_aftermarket_part) THEN greatest(s.lambda, 0.5)
            ELSE s.lambda END                                                               AS lambda,
       CASE WHEN sc.part_id IS NOT NULL THEN 1.5 + (s.part_id % 3) * 0.5 ELSE s.size_scale END AS size_scale,
       s.dead AND sc.part_id IS NULL
              AND s.part_id NOT IN (:story_old_part, :story_new_part, :story_oem_part, :story_aftermarket_part) AS dead,
       sc.first_week AS peak_from, sc.last_week AS peak_to, coalesce(3 + (sc.part_id / 8) % 3, 1) AS peak
FROM tmp_series s
LEFT JOIN (SELECT p.id AS part_id, sp.first_week, sp.last_week
           FROM catalog.part p
           JOIN ref.part_category c ON c.id = p.category_id
           JOIN tmp_category_profile cp ON cp.category_code = c.code
           JOIN tmp_season_profile sp ON sp.profile = cp.profile
           JOIN ref.unit_of_measure u ON u.id = p.uom_id AND u.code <> 'L'
           WHERE p.id % 8 = 0
             AND p.oem_part_number NOT IN ('CP-4821','0011534571','0011534580','0011534592','0006673220','0001970050','0001970120')
             AND p.oem_part_number !~ '^(RE9000|F9000|V9000000|9000000|9100000)'
             AND p.id NOT IN (:story_old_part, :story_new_part, :story_oem_part, :story_aftermarket_part)) sc ON sc.part_id = s.part_id
ORDER BY s.warehouse_id, s.part_id;
DROP TABLE tmp_series;
ALTER TABLE tmp_series_story RENAME TO tmp_series;

-- ---------------------------------------------------------------------------
-- 5. Two years of ERP demand history through the import pipeline
-- ---------------------------------------------------------------------------
INSERT INTO raw.import_batch (source, file_name, file_sha256, uploaded_by)
VALUES ('demand_history', 'erp_demand_history_2y.csv', encode(sha256('demo-history-v1'::bytea), 'hex'),
        '00000000-0000-4000-8000-000000000009') RETURNING id AS hist_batch \gset

INSERT INTO raw.demand_history_row (import_batch_id, line_no, doc_date, warehouse_code, brand_code, oem_part_number, quantity, doc_ref)
SELECT :hist_batch, row_number() OVER (ORDER BY d.doc_date, d.warehouse_id, d.part_id),
       to_char(d.doc_date, 'YYYY-MM-DD'), w.code, b.code, p.oem_part_number,
       d.qty::text, 'ERP-S' || lpad((row_number() OVER (ORDER BY d.doc_date, d.warehouse_id, d.part_id))::text, 8, '0')
FROM (
    SELECT s.warehouse_id, s.part_id,
           wk + (floor(random() * 6))::int AS doc_date,
           CASE WHEN s.uom = 'L' THEN 20 * (1 + floor(-ln(1 - random()) * 0.8))
                ELSE 1 + floor(-ln(1 - random()) * s.size_scale) END
           * CASE WHEN random() < 0.0004 THEN 25 ELSE 1 END                  -- rare one-off bulk orders (US08)
           * CASE WHEN extract(week FROM k.wk) BETWEEN s.peak_from AND s.peak_to THEN s.peak ELSE 1 END   -- showcase peak
           AS qty,
           random() AS occ, s.lambda,
           CASE WHEN s.peak_from IS NULL THEN ac.seasonal_weight ELSE 1 END AS seasonal_weight, s.dead, wk
    FROM tmp_series s
    CROSS JOIN generate_series(:'hist_start'::date, :'go_live'::date - 7, interval '1 week') AS g(wk_ts)
    CROSS JOIN LATERAL (SELECT g.wk_ts::date AS wk) k
    JOIN ref.agro_calendar_week ac ON ac.iso_week = extract(week FROM k.wk)
    ORDER BY s.warehouse_id, s.part_id, k.wk
) d
JOIN inventory.warehouse w ON w.id = d.warehouse_id
JOIN catalog.part p ON p.id = d.part_id
JOIN catalog.brand b ON b.id = p.brand_id
WHERE d.occ < 1 - exp(-d.lambda * d.seasonal_weight)
  AND NOT (d.dead AND d.wk >= :'go_live'::date - 365)
  AND NOT (d.part_id = :story_old_part AND d.wk >= :'go_live'::date - 70)     -- superseded 10 weeks before go-live
  AND NOT (d.part_id = :story_new_part AND d.wk < :'go_live'::date - 70) ORDER BY 1, 2;

UPDATE raw.import_batch SET total_rows = (SELECT count(*) FROM raw.demand_history_row WHERE import_batch_id = :hist_batch) WHERE id = :hist_batch;
SELECT status, message FROM staging.process_batch(:hist_batch);

-- A correction file: 150 rows already imported + 40 new + 10 invalid (5 %: passes the gate)
INSERT INTO raw.import_batch (source, file_name, file_sha256, uploaded_by)
VALUES ('demand_history', 'erp_demand_corrections.csv', encode(sha256('demo-history-corrections'::bytea), 'hex'),
        '00000000-0000-4000-8000-000000000009') RETURNING id AS corr_batch \gset
INSERT INTO raw.demand_history_row (import_batch_id, line_no, doc_date, warehouse_code, brand_code, oem_part_number, quantity, doc_ref)
SELECT :corr_batch, row_number() OVER (ORDER BY src, n), doc_date, warehouse_code, brand_code, oem_part_number, quantity, doc_ref
FROM (
    SELECT 1 AS src, line_no AS n, doc_date, warehouse_code, brand_code, oem_part_number, quantity, doc_ref
    FROM raw.demand_history_row WHERE import_batch_id = :hist_batch AND line_no % 997 = 0 AND line_no <= 997 * 150
    UNION ALL
    SELECT 2, line_no, doc_date, warehouse_code, brand_code, oem_part_number, quantity, 'ERP-C' || line_no
    FROM raw.demand_history_row WHERE import_batch_id = :hist_batch AND line_no % 1999 = 1 AND line_no <= 1999 * 40
    UNION ALL
    SELECT 3, n, d, wc, bc, oem, q, 'ERP-BAD' || n FROM (VALUES
        (1, '2025-13-01', 'VLN', 'JD', 'RE900001', '2'),   (2, '01.02.2025', 'VLN', 'JD', 'RE900001', '1'),
        (3, '2025-03-03', 'XXX', 'JD', 'RE900001', '1'),   (4, '2025-03-03', 'KNS', 'JD', 'NOPE-1', '1'),
        (5, '2025-03-03', 'KNS', 'JD', 'RE900002', '-4'),  (6, '2025-03-03', 'KNS', 'JD', 'RE900002', 'two'),
        (7, '2099-01-01', 'KNS', 'JD', 'RE900002', '1'),   (8, '2025-03-04', 'MRJ', 'ZZ', 'RE900002', '1'),
        (9, '',           'KNS', 'JD', 'RE900002', '1'),   (10,'2025-03-05', 'KNS', 'JD', 'RE900003', '1e9')
    ) AS bad (n, d, wc, bc, oem, q)
) x ORDER BY 1, 2;
UPDATE raw.import_batch SET total_rows = (SELECT count(*) FROM raw.demand_history_row WHERE import_batch_id = :corr_batch) WHERE id = :corr_batch;
SELECT status, message FROM staging.process_batch(:corr_batch);

-- A bad catalogue update (3 of 38 rows invalid = 7.9 % > 5 %): rejected as a whole.
INSERT INTO raw.import_batch (source, file_name, file_sha256, uploaded_by)
VALUES ('part_catalog', 'catalogue_price_update_bad.csv', encode(sha256('demo-catalogue-bad'::bytea), 'hex'),
        '00000000-0000-4000-8000-000000000001') RETURNING id AS bad_batch \gset
INSERT INTO raw.part_catalog_row (import_batch_id, line_no, brand_code, oem_part_number, description, category_code, uom_code, weight_kg, unit_cost, condition_based)
SELECT :bad_batch, row_number() OVER (ORDER BY p.id), b.code, p.oem_part_number, p.description, c.code, u.code,
       p.weight_kg::text, round(p.unit_cost * 1.03, 2)::text, 'no'
FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id JOIN ref.part_category c ON c.id = p.category_id
JOIN ref.unit_of_measure u ON u.id = p.uom_id
WHERE b.code = 'CLAAS' AND p.id % 5 = 0 AND p.oem_part_number <> 'CP-4821'
ORDER BY p.id LIMIT 35;
INSERT INTO raw.part_catalog_row (import_batch_id, line_no, brand_code, oem_part_number, description, category_code, uom_code, weight_kg, unit_cost, condition_based) VALUES
    (:bad_batch, 36, 'KUBOTA', 'K1234-5678', 'Unknown brand oil filter', 'OIL_FILTER', 'PCS', '0.5', '22.00', 'no'),
    (:bad_batch, 37, 'CLAAS',  '0099999999', 'Price not a number',       'OIL_FILTER', 'PCS', '0.5', 'abc',   'no'),
    (:bad_batch, 38, 'CLAAS',  '0099999999', 'Duplicate line',           'OIL_FILTER', 'PCS', '0.5', '22.00', 'no');
UPDATE raw.import_batch SET total_rows = 38 WHERE id = :bad_batch;
SELECT status, message FROM staging.process_batch(:bad_batch);

-- ---------------------------------------------------------------------------
-- 6. Go-live: opening balances and safety stock from the demand model
-- ---------------------------------------------------------------------------
UPDATE inventory.warehouse_part wp
   SET safety_stock_qty = CASE WHEN s.uom = 'L' THEN 20 * ceil(s.lambda * 1.5) ELSE ceil(s.lambda * s.size_scale * 1.5) END
  FROM tmp_series s
 WHERE s.warehouse_id = wp.warehouse_id AND s.part_id = wp.part_id;

INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note)
SELECT (:'go_live'::date + time '06:00') AT TIME ZONE 'Europe/Vilnius', s.warehouse_id, s.part_id, 'OPENING_BALANCE',
       CASE WHEN s.uom = 'L' THEN 20 * (2 + floor(random() * 12))
            WHEN s.dead THEN 2 + floor(random() * 10)
            ELSE greatest(1, ceil(s.lambda * (1 + s.size_scale) * (3 + random() * 14))) END,
       p.unit_cost, 'Go-live stock count'
FROM tmp_series s JOIN catalog.part p ON p.id = s.part_id
WHERE random() < 0.93                                     -- a few series start with zero stock
ORDER BY s.warehouse_id, s.part_id;

-- UC01 scenario: CP-4821 surplus in Klaipėda (38, safety 8), shortage in Panevėžys.
UPDATE inventory.warehouse_part wp SET safety_stock_qty = CASE w.code WHEN 'KLP' THEN 8 WHEN 'PNV' THEN 4 ELSE 2 END
FROM inventory.warehouse w, catalog.part p
WHERE w.id = wp.warehouse_id AND p.id = wp.part_id AND p.oem_part_number = 'CP-4821';
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note, adjustment_reason_id)
SELECT (:'go_live'::date + time '07:00') AT TIME ZONE 'Europe/Vilnius', w.id, p.id, 'ADJUSTMENT_IN',
       CASE w.code WHEN 'KLP' THEN 38 WHEN 'PNV' THEN 6 ELSE 3 END - coalesce(b.on_hand_qty, 0), p.unit_cost, 'UC01 scenario stock count',
       (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION')
FROM inventory.warehouse w CROSS JOIN catalog.part p
LEFT JOIN inventory.stock_balance b ON b.warehouse_id = w.id AND b.part_id = p.id
WHERE p.oem_part_number = 'CP-4821'
  AND CASE w.code WHEN 'KLP' THEN 38 WHEN 'PNV' THEN 6 ELSE 3 END > coalesce(b.on_hand_qty, 0) ORDER BY 1, 2, 3, 5, 6, 8;
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note, adjustment_reason_id)
SELECT (:'go_live'::date + time '07:00') AT TIME ZONE 'Europe/Vilnius', w.id, p.id, 'ADJUSTMENT_OUT',
       b.on_hand_qty - CASE w.code WHEN 'KLP' THEN 38 WHEN 'PNV' THEN 6 ELSE 3 END, p.unit_cost, 'UC01 scenario stock count',
       (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION')
FROM inventory.warehouse w CROSS JOIN catalog.part p
JOIN inventory.stock_balance b ON b.warehouse_id = w.id AND b.part_id = p.id
WHERE p.oem_part_number = 'CP-4821'
  AND CASE w.code WHEN 'KLP' THEN 38 WHEN 'PNV' THEN 6 ELSE 3 END < b.on_hand_qty ORDER BY 1, 2, 3, 5, 6, 8;

-- Service-kit parts are well stocked at every hub.
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note, adjustment_reason_id)
SELECT (:'go_live'::date + time '07:30') AT TIME ZONE 'Europe/Vilnius', wp.warehouse_id, p.id, 'ADJUSTMENT_IN',
       CASE WHEN u.code = 'L' THEN 400 ELSE 12 END, p.unit_cost, 'Service kit stock build-up', (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION')
FROM catalog.part p JOIN ref.unit_of_measure u ON u.id = p.uom_id
JOIN inventory.warehouse_part wp ON wp.part_id = p.id
WHERE p.oem_part_number ~ '^(00115345|0006673220|000197|RE9000|F9000|V9000000|9000000|9100000)' ORDER BY 1, 2, 3, 5, 6, 8;

-- Live counter sales after go-live (never more than the opening stock of a series).
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, external_doc_ref, created_by)
SELECT x.occurred_at, x.warehouse_id, x.part_id, 'ISSUE_SALE', x.qty, x.unit_cost, x.doc, '00000000-0000-4000-8000-000000000008'
FROM (
    SELECT c.*, sum(c.qty) OVER (PARTITION BY c.warehouse_id, c.part_id ORDER BY c.occurred_at
                                 ROWS UNBOUNDED PRECEDING) AS cum, b.available_qty
    FROM (
        SELECT s.warehouse_id, s.part_id, p.unit_cost,
               ((:'go_live'::date + d) + time '10:00' + (random() * interval '7 hours')) AT TIME ZONE 'Europe/Vilnius' AS occurred_at,
               CASE WHEN s.uom = 'L' THEN 20 ELSE 1 + floor(-ln(1 - random()) * s.size_scale) END AS qty,
               'POS-' || lpad((row_number() OVER (ORDER BY s.warehouse_id, s.part_id, d))::text, 7, '0') AS doc,
               random() AS occ, s.lambda, s.dead
        FROM tmp_series s
        JOIN catalog.part p ON p.id = s.part_id
        CROSS JOIN generate_series(0, (current_date - :'go_live'::date) - 1) AS d
        ORDER BY s.warehouse_id, s.part_id, d
    ) c
    JOIN inventory.stock_balance b ON b.warehouse_id = c.warehouse_id AND b.part_id = c.part_id
    WHERE c.occ < 1 - exp(-c.lambda / 7.0) AND NOT c.dead
      AND c.part_id <> (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821')
) x
WHERE x.cum <= x.available_qty - 0
ORDER BY x.occurred_at;

-- ---------------------------------------------------------------------------
-- 7. Fleet: customers (pseudonymised), models, OEM plans + kits, machines, readings
-- ---------------------------------------------------------------------------
-- Fictional names (PR 7l1b): every third customer is a private farmer (personal data, masked in the API without
-- Fleet.Customer.ViewPersonalData), the others are farm companies.
INSERT INTO fleet.customer (customer_code, erp_ref_hash, region_warehouse_id, farm_size_ha, name, kind)
SELECT 'CUST-' || lpad(g::text, 6, '0'), util.pseudonymise('ERP-CUST-' || g),
       w.ids[1 + floor(random() * array_length(w.ids, 1))::int],
       round((50 + random() * 3000)::numeric, 1),
       CASE WHEN g % 3 = 0
            THEN (ARRAY['Jonas', 'Petras', 'Antanas', 'Ona', 'Rūta', 'Mindaugas', 'Laima', 'Kęstutis'])[1 + (g / 3) % 8] || ' '
                 || (ARRAY['Kazlauskas', 'Petrauskas', 'Jankauskas', 'Stankevičius', 'Vasiliauskas', 'Žukauskas', 'Butkus'])[1 + (g / 24) % 7]
            ELSE (ARRAY['Žalioji Lanka', 'Derlingas Laukas', 'Agro Vilnis', 'Nemuno Slėnis', 'Saulėtekis', 'Aukso Varpa'])[1 + g % 6]
                 || ' ' || g || ' ŽŪB' END,
       CASE WHEN g % 3 = 0 THEN 'individual' ELSE 'company' END
FROM generate_series(1, 250) g
CROSS JOIN (SELECT array_agg(id ORDER BY id) AS ids FROM inventory.warehouse) w
ORDER BY g;

INSERT INTO fleet.machine_model (brand_id, machine_type_id, model_name, code)
SELECT b.id, t.id, m.model, m.code
FROM (VALUES ('CLAAS','COMBINE','Lexion 8700','CL-LEX-8700'), ('CLAAS','COMBINE','Lexion 7600','CL-LEX-7600'),
             ('CLAAS','TRACTOR','Axion 870','CL-AXI-870'),
             ('JD','TRACTOR','6R 150','JD-6R-150'), ('JD','TRACTOR','8R 410','JD-8R-410'), ('JD','COMBINE','S780','JD-S780'),
             ('FENDT','TRACTOR','724 Vario','FE-724-VARIO'), ('FENDT','TRACTOR','942 Vario','FE-942-VARIO'),
             ('MF','TRACTOR','8S.265','MF-8S-265'), ('MF','TRACTOR','7S.180','MF-7S-180'),
             ('CASE','TRACTOR','Magnum 340','CASE-MAGNUM-340'), ('NH','COMBINE','CR8.90','NH-CR8-90'), ('NH','TRACTOR','T7.270','NH-T7-270'),
             ('LEMKEN','PLOUGH','Juwel 8','LE-JUWEL-8'), ('VAD','SEEDER','Rapid A 600J','VAD-RAPID-A600J')) AS m (brand, mtype, model, code)
JOIN catalog.brand b ON b.code = m.brand JOIN ref.machine_type t ON t.code = m.mtype ORDER BY 1, 2, 3, 4;

-- OEM intervals differ by brand (finding F5, Appendix C.9)
-- Calendar intervals (STAGE_6_PLAN F3): engine service yearly, transmission service every two years, whichever comes first.
INSERT INTO fleet.maintenance_plan (model_id, interval_hours, name, interval_months)
SELECT mm.id, iv.h, iv.label, CASE WHEN iv.label = 'Engine service' THEN 12 ELSE 24 END
FROM fleet.machine_model mm
JOIN catalog.brand b ON b.id = mm.brand_id
JOIN ref.machine_type t ON t.id = mm.machine_type_id AND t.code IN ('TRACTOR', 'COMBINE')
CROSS JOIN LATERAL (VALUES
    (CASE b.code WHEN 'FENDT' THEN 750 WHEN 'CASE' THEN 600 WHEN 'NH' THEN 600 ELSE 500 END, 'Engine service'),
    (CASE b.code WHEN 'FENDT' THEN 1800 WHEN 'CASE' THEN 1200 WHEN 'NH' THEN 1200 ELSE 1500 END, 'Transmission & hydraulic service')
) AS iv (h, label) ORDER BY 1, 2, 3, 4;

-- Kits: engine service = oil filter + fuel filter + engine oil (+ UC02 parts for Lexion);
--       transmission service = hydraulic filter x2 + transmission oil.
INSERT INTO fleet.maintenance_plan_part (maintenance_plan_id, part_id, quantity)
SELECT mp.id, p.id,
       CASE c.code WHEN 'ENGINE_OIL' THEN CASE WHEN t.code = 'COMBINE' THEN 30 ELSE 18 END
                   WHEN 'TRANS_OIL'  THEN CASE WHEN t.code = 'COMBINE' THEN 40 ELSE 60 END
                   WHEN 'HYD_FILTER' THEN CASE WHEN mp.name LIKE 'Transmission%' THEN 2 ELSE 1 END
                   ELSE 1 END
FROM fleet.maintenance_plan mp
JOIN fleet.machine_model mm ON mm.id = mp.model_id
JOIN ref.machine_type t ON t.id = mm.machine_type_id
JOIN catalog.part p ON p.brand_id = mm.brand_id
JOIN ref.part_category c ON c.id = p.category_id
WHERE p.oem_part_number IN ('0011534571','0011534580','0011534592','0006673220','0001970050','0001970120',
                            'RE900001','RE900002','RE900003','RE900004','RE900005',
                            'F900001.010','F900002.010','F900003.010','F900004.010','F900005.010',
                            'V900000001','V900000002','V900000003','V900000004','V900000005',
                            '90000001','90000002','90000003','90000004','90000005',
                            '91000001','91000002','91000003','91000004','91000005')
  AND ((mp.name = 'Engine service' AND (c.code IN ('OIL_FILTER', 'FUEL_FILTER', 'ENGINE_OIL')
                                         OR (mm.model_name LIKE 'Lexion%' AND c.code IN ('HYD_FILTER', 'BELTS'))))
    OR (mp.name LIKE 'Transmission%' AND c.code IN ('HYD_FILTER', 'TRANS_OIL'))) ORDER BY 1, 2, 3;

-- The fleet gets its own random sequence: the steps above draw a number of random values that depends on the calendar
-- (the weeks of the demand history) and on the number of SKUs, so without a new seed the generated fleet, and with it
-- the share of calendar-overdue plans the guard below checks, changed with the day the script ran (plan 12.1).
SELECT setseed(0.2027);

-- Commissioned in April of the manufacture year as seen from 30 November 2026: the dates move with the day the script
-- runs, like every other date here, so a machine below its first threshold (which keeps the commissioning date as its
-- calendar anchor) does not drift into calendar-overdue as the calendar moves on (STAGE_7_PLAN 12.1, tools/demo_dates.sh).
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, commissioned_on)
SELECT upper(substr(md5('vin-' || g), 1, 17)), m.id, c.id, oc.id, c.region_warehouse_id, y.yr,
       make_date(y.yr, 4, 1) + (current_date - DATE '2026-11-30')
FROM (SELECT g,
             1 + floor(random() * 15)::int AS model_rn,
             1 + floor(random() * 250)::int AS cust_rn,
             CASE WHEN random() < 0.70 THEN 'NORMAL' WHEN random() < 0.5 THEN 'SEVERE_DUST'
                  WHEN random() < 0.6 THEN 'HIGH_LOAD' ELSE 'NON_OEM' END AS cond,
             2008 + floor(random() * 18)::int AS yr
      FROM generate_series(1, 500) g ORDER BY g) x
CROSS JOIN LATERAL (SELECT x.yr) y (yr)
JOIN (SELECT id, row_number() OVER (ORDER BY id) rn FROM fleet.machine_model) m ON m.rn = x.model_rn
JOIN (SELECT id, region_warehouse_id, row_number() OVER (ORDER BY id) rn FROM fleet.customer) c ON c.rn = x.cust_rn
JOIN ref.operating_condition oc ON oc.code = x.cond ORDER BY 1, 2, 3, 4, 5, 6, 7;

-- Four readings per machine in the year before go-live (plausible increments).
INSERT INTO fleet.engine_hours_reading (machine_id, reading_hours, read_at, source)
SELECT r.machine_id,
       round(r.base + sum(r.inc) OVER (PARTITION BY r.machine_id ORDER BY r.k), 1),
       r.read_at, 'import'
FROM (
    SELECT m.id AS machine_id, k,
           (2026 - m.manufacture_year) * (250 + (m.id % 7) * 60) AS base,
           CASE WHEN k = 1 THEN 0 ELSE (40 + random() * 260)::numeric END AS inc,
           ((:'go_live'::date - 330 + (k - 1) * 100) + time '09:00') AT TIME ZONE 'Europe/Vilnius' AS read_at
    FROM fleet.machine m CROSS JOIN generate_series(1, 4) k
    ORDER BY m.id, k
) r
ORDER BY r.machine_id, r.read_at;

-- UC02 machine: Claas Lexion 8700 of a Panevėžys customer, last reading 440 h.
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, commissioned_on)
SELECT 'LX901PNV2026', mm.id, c.id, oc.id, w.id, 2025, DATE '2025-06-15'
FROM fleet.machine_model mm, inventory.warehouse w, ref.operating_condition oc,
     LATERAL (SELECT id FROM fleet.customer WHERE region_warehouse_id = w.id ORDER BY id LIMIT 1) c
WHERE mm.model_name = 'Lexion 8700' AND w.code = 'PNV' AND oc.code = 'NORMAL' ORDER BY 2, 3, 4, 5, 6, 7;
INSERT INTO fleet.engine_hours_reading (machine_id, reading_hours, read_at, source)
SELECT id, 440, ((:'go_live'::date - 20) + time '08:00') AT TIME ZONE 'Europe/Vilnius', 'service_visit'
FROM fleet.machine WHERE vin = 'LX901PNV2026' ORDER BY 1, 2, 3;

-- ---------------------------------------------------------------------------
-- 8. Live operations after go-live, executed through the business functions
-- ---------------------------------------------------------------------------
-- Acts as a signed-in user the way SessionContextInterceptor does (MODULE_MAPPING 3.6): app.user_id,
-- app.user_roles, app.user_permissions (ADR 0028) and app.warehouse_ids (ADR 0026). The application takes them from the
-- user's claims; this script reads them from iam: roles and their permissions from the employee's position. NULL clears
-- the session user.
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

-- UC02: Mantas logs 512 h on the Lexion -> 500 h service drafted (its kit is soft-reserved at Panevėžys below)
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000004');
SELECT * FROM fleet.log_engine_hours((SELECT id FROM fleet.machine WHERE vin = 'LX901PNV2026'), 512, now() - interval '3 hours');

-- Jonas logs new readings for 60 machines (some cross a service threshold)
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000005');
SELECT count(*) AS drafted_service_orders
FROM (SELECT m.id, m.current_engine_hours FROM fleet.machine m
      JOIN fleet.machine_model mm ON mm.id = m.model_id
      JOIN ref.machine_type t ON t.id = mm.machine_type_id AND t.code IN ('TRACTOR', 'COMBINE')
      WHERE m.vin <> 'LX901PNV2026' ORDER BY m.id LIMIT 60) x
CROSS JOIN LATERAL fleet.log_engine_hours(x.id, x.current_engine_hours + 30 + (x.id % 5) * 45, now() - interval '1 day') so;

-- Inventory reserves the drafted kits as its consumer of ServiceOrderDrafted does (STAGE_6_PLAN 5.3, PR 6g2): soft holds
-- for 7 days via inventory.reserve_service_kit, then Fleet stores the held quantity and moves full kits to parts_reserved,
-- as its consumer of ServiceKitReserved does. The events themselves are not replayed by this SQL script.
DO $$
DECLARE
    v_so record;
BEGIN
    FOR v_so IN SELECT so.id, so.warehouse_id FROM fleet.service_order so WHERE so.status = 'draft' ORDER BY so.id LOOP
        UPDATE fleet.service_order_line l SET qty_reserved = k.reserved_qty
        FROM inventory.reserve_service_kit(
                 v_so.warehouse_id,
                 (SELECT array_agg(id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                 (SELECT array_agg(part_id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                 (SELECT array_agg(qty_required ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                 now() + interval '7 days') k
        WHERE l.id = k.service_order_line_id;
        UPDATE fleet.service_order SET kit_reserved_at = now() WHERE id = v_so.id;
        UPDATE fleet.service_order SET status = 'parts_reserved'
        WHERE id = v_so.id
          AND EXISTS (SELECT 1 FROM fleet.service_order_line WHERE service_order_id = v_so.id)
          AND NOT EXISTS (SELECT 1 FROM fleet.service_order_line WHERE service_order_id = v_so.id AND qty_reserved < qty_required);
    END LOOP;
END $$;

-- Complete 10 service orders (parts issued -> ISSUE_SERVICE demand)
SELECT fleet.complete_service_order(so.id, m.current_engine_hours)
FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id
WHERE so.status = 'parts_reserved' AND m.vin <> 'LX901PNV2026'
ORDER BY so.id LIMIT 10;

-- Inventory issues the completed kits as its consumer of ServiceOrderCompleted does (STAGE_6_PLAN 5.4, PR 6h2), and Fleet
-- stores the issued quantities as its consumer of ServiceKitIssued does. The planned-kit share of each line (set by Fleet's
-- completion trigger) is recorded first, as the consumer does, so the demo's demand history keeps planned kits out of the
-- statistical series (ADR 0034 amendment, STAGE_8_PLAN 14.3).
DO $$
DECLARE
    v_so record;
BEGIN
    FOR v_so IN SELECT so.id, so.warehouse_id FROM fleet.service_order so
                WHERE so.status = 'completed' AND EXISTS (SELECT 1 FROM fleet.service_order_line l WHERE l.service_order_id = so.id AND l.qty_issued < l.qty_required)
                ORDER BY so.id LOOP
        PERFORM inventory.record_planned_kit(
                    (SELECT array_agg(id ORDER BY id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                    (SELECT array_agg(qty_planned ORDER BY id) FROM fleet.service_order_line WHERE service_order_id = v_so.id));
        UPDATE fleet.service_order_line l SET qty_issued = k.issued_qty, qty_reserved = 0
        FROM inventory.issue_service_kit(
                 v_so.warehouse_id,
                 (SELECT array_agg(id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                 (SELECT array_agg(part_id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id),
                 (SELECT array_agg(qty_required - qty_issued ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = v_so.id)) k
        WHERE l.id = k.service_order_line_id;
    END LOOP;
END $$;

-- An unplanned chopper rebuild at Panevėžys needs 8 x CP-4821 (no stock reserved yet) — UC01 maintenance demand
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000004');
WITH so AS (
    INSERT INTO fleet.service_order (machine_id, warehouse_id, created_by)
    SELECT m.id, w.id, '00000000-0000-4000-8000-000000000004'
    FROM fleet.machine m, inventory.warehouse w WHERE m.vin = 'LX901PNV2026' AND w.code = 'PNV'
    RETURNING id)
INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required)
SELECT so.id, p.id, 8 FROM so, catalog.part p WHERE p.oem_part_number = 'CP-4821';

-- Fleet screens (STAGE_6_PLAN 6j/6k): every service-order state and both due edge cases exist after "Load demo data".
-- The chopper rebuild above stays "reserving": its ServiceOrderDrafted was never sent, so Inventory never answered.
-- Overdue: a John Deere 6R 150 in Vilnius, 80 h past its 2,500 h engine service, with no open order.
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, commissioned_on)
SELECT 'JD6R150VLN2019OVD', mm.id, c.id, oc.id, w.id, 2019, DATE '2019-04-01'
FROM fleet.machine_model mm, inventory.warehouse w, ref.operating_condition oc,
     LATERAL (SELECT id FROM fleet.customer WHERE region_warehouse_id = w.id ORDER BY id LIMIT 1) c
WHERE mm.model_name = '6R 150' AND w.code = 'VLN' AND oc.code = 'NORMAL' ORDER BY 2, 3, 4, 5, 6, 7;
-- Due in a few hours: three Fendt 724 Vario of one Klaipėda farm, commissioned ten months ago and 8 h before their first
-- 750 h engine service (due by hours: the yearly calendar interval ends about six weeks later). FT724KLP2024DEMO is the
-- one of the demo walkthrough; the end-to-end scenario (6l) uses one per viewport, as each run services its machine.
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, commissioned_on)
SELECT v.vin, mm.id, c.id, oc.id, w.id, 2025, current_date - 310
FROM (VALUES ('FT724KLP2024DEMO'), ('FT724KLP2024DEMO2'), ('FT724KLP2024DEMO3')) AS v (vin),
     fleet.machine_model mm, inventory.warehouse w, ref.operating_condition oc,
     LATERAL (SELECT id FROM fleet.customer WHERE region_warehouse_id = w.id ORDER BY id LIMIT 1) c
WHERE mm.model_name = '724 Vario' AND w.code = 'KLP' AND oc.code = 'NORMAL'
ORDER BY v.vin;
INSERT INTO fleet.engine_hours_reading (machine_id, reading_hours, read_at, source)
SELECT m.id, r.hours, ((current_date - r.days_ago) + time '09:00') AT TIME ZONE 'Europe/Vilnius', r.source::fleet.reading_source
FROM fleet.machine m
JOIN (VALUES ('JD6R150VLN2019OVD', 300, 2300.0, 'import'), ('JD6R150VLN2019OVD', 200, 2420.0, 'import'),
             ('JD6R150VLN2019OVD', 100, 2560.0, 'import'), ('JD6R150VLN2019OVD', 20, 2580.0, 'import'),
             ('FT724KLP2024DEMO', 300, 60.0, 'import'), ('FT724KLP2024DEMO', 200, 300.0, 'import'),
             ('FT724KLP2024DEMO', 100, 520.0, 'import'), ('FT724KLP2024DEMO', 1, 742.0, 'telematics')) AS r (vin, days_ago, hours, source)
  ON m.vin = r.vin OR (r.vin = 'FT724KLP2024DEMO' AND m.vin IN ('FT724KLP2024DEMO2', 'FT724KLP2024DEMO3'))
ORDER BY m.id, r.days_ago DESC;

-- The demo story, item 5 (STAGE_8_PLAN section 8, PR 8k1): a maintenance cluster, 12 Lexion 8700 of a Panevėžys farming
-- group whose telematics readings (about 2 h a day) reach the 500 h engine service 2 to 6 weeks from today, so PNV's oil
-- and fuel filters carry a visible maintenance reserve (b). Placed relative to today, like every date here.
INSERT INTO fleet.machine (vin, model_id, customer_id, operating_condition_id, home_warehouse_id, manufacture_year, commissioned_on)
SELECT format('LX87PNVCL%s2026', lpad(k::text, 2, '0')), mm.id, c.id, oc.id, w.id, 2026, current_date - 200
FROM generate_series(1, 12) k
CROSS JOIN fleet.machine_model mm CROSS JOIN inventory.warehouse w CROSS JOIN ref.operating_condition oc
CROSS JOIN LATERAL (SELECT id FROM fleet.customer WHERE region_warehouse_id = w.id AND kind = 'company' ORDER BY id LIMIT 1) c
WHERE mm.model_name = 'Lexion 8700' AND w.code = 'PNV' AND oc.code = 'NORMAL'
ORDER BY k;
INSERT INTO fleet.engine_hours_reading (machine_id, reading_hours, read_at, source)
SELECT m.id, round(500 - 14 * (2 + 4.0 * (k - 1) / 11) - 2 * (r.days_ago - 1), 1),
       ((current_date - r.days_ago) + time '09:00') AT TIME ZONE 'Europe/Vilnius', 'telematics'
FROM generate_series(1, 12) k
JOIN fleet.machine m ON m.vin = format('LX87PNVCL%s2026', lpad(k::text, 2, '0'))
CROSS JOIN (VALUES (120), (60), (1)) AS r (days_ago)
ORDER BY m.id, r.days_ago DESC;

-- Reserves an order's kit and stores the answer, as the consumers of ServiceOrderDrafted and ServiceKitReserved do.
CREATE FUNCTION pg_temp.t001_reserve_kit(p_order bigint) RETURNS void LANGUAGE sql AS $$
    UPDATE fleet.service_order_line l SET qty_reserved = k.reserved_qty
    FROM inventory.reserve_service_kit(
             (SELECT warehouse_id FROM fleet.service_order WHERE id = p_order),
             (SELECT array_agg(id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = p_order),
             (SELECT array_agg(part_id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = p_order),
             (SELECT array_agg(qty_required ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = p_order),
             now() + interval '7 days') k
    WHERE l.id = k.service_order_line_id;
    UPDATE fleet.service_order SET kit_reserved_at = now() WHERE id = p_order;
$$;

-- An unplanned repair needing more than the hub holds: `p_extra` units above what is available of a part that is in no kit.
CREATE FUNCTION pg_temp.t001_short_repair(p_offset int, p_extra numeric) RETURNS bigint LANGUAGE sql AS $$
    WITH pick AS (
        SELECT b.warehouse_id, b.part_id, b.on_hand_qty - b.reserved_qty AS available
        FROM inventory.stock_balance b
        WHERE b.on_hand_qty - b.reserved_qty BETWEEN 1 AND 4
          AND NOT EXISTS (SELECT 1 FROM fleet.maintenance_plan_part k WHERE k.part_id = b.part_id)
          AND b.part_id <> (SELECT id FROM catalog.part WHERE oem_part_number = 'CP-4821')   -- the UC01 scenario stays as it is
          AND EXISTS (SELECT 1 FROM fleet.machine m WHERE m.home_warehouse_id = b.warehouse_id)
        ORDER BY b.part_id, b.warehouse_id OFFSET p_offset LIMIT 1
    ), so AS (
        INSERT INTO fleet.service_order (machine_id, warehouse_id, created_by)
        SELECT (SELECT id FROM fleet.machine WHERE home_warehouse_id = pick.warehouse_id ORDER BY id LIMIT 1),
               pick.warehouse_id, '00000000-0000-4000-8000-000000000004'
        FROM pick
        RETURNING id
    ), line AS (
        INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required)
        SELECT so.id, pick.part_id, pick.available + p_extra FROM so, pick
        RETURNING service_order_id
    )
    SELECT service_order_id FROM line;
$$;

SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000004');   -- Mantas, service engineer
-- In progress: the first full kit of the other machines is started.
UPDATE fleet.service_order SET status = 'in_progress'
WHERE id = (SELECT so.id FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id
            WHERE so.status = 'parts_reserved' AND m.vin <> 'LX901PNV2026' ORDER BY so.id LIMIT 1);
-- Cancelled: the next one, and Inventory releases its holds (ServiceOrderCancelled, PR 6h3).
SELECT fleet.cancel_service_order(x.id, 'Customer postponed the service to after the harvest'),
       inventory.release_service_kit(ARRAY(SELECT id FROM fleet.service_order_line WHERE service_order_id = x.id))
FROM (SELECT so.id FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id
      WHERE so.status = 'parts_reserved' AND m.vin <> 'LX901PNV2026' ORDER BY so.id LIMIT 1) x;
-- Partial kit: an open repair of which the hub holds all it has, 3 units short.
SELECT pg_temp.t001_reserve_kit(pg_temp.t001_short_repair(0, 3));
-- Completed with a shortfall (F7): a repair 2 units short is completed; Inventory issues what it has.
SELECT pg_temp.t001_short_repair(1, 2) AS short_order \gset
SELECT pg_temp.t001_reserve_kit(:short_order);
SELECT fleet.complete_service_order(:short_order, m.current_engine_hours)
FROM fleet.service_order so JOIN fleet.machine m ON m.id = so.machine_id WHERE so.id = :short_order;
SELECT inventory.record_planned_kit(
           (SELECT array_agg(id ORDER BY id) FROM fleet.service_order_line WHERE service_order_id = :short_order),
           (SELECT array_agg(qty_planned ORDER BY id) FROM fleet.service_order_line WHERE service_order_id = :short_order));
UPDATE fleet.service_order_line l SET qty_issued = k.issued_qty, qty_reserved = 0
FROM inventory.issue_service_kit(
         (SELECT warehouse_id FROM fleet.service_order WHERE id = :short_order),
         (SELECT array_agg(id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = :short_order),
         (SELECT array_agg(part_id ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = :short_order),
         (SELECT array_agg(qty_required ORDER BY part_id) FROM fleet.service_order_line WHERE service_order_id = :short_order)) k
WHERE l.id = k.service_order_line_id;

-- Service history imported from the ERP: each plan of a generated machine that has no service order for it gets one completed
-- service at the last threshold it passed, placed in calendar terms from "today minus one interval" by a hash of VIN
-- and plan (so the random sequence of this script stays as it was): about 5 % of the plans are 4 to 33 days past their
-- calendar due date, the rest 4 days or more inside the interval. The margins absorb the month-length rounding of date
-- arithmetic, so the overdue set is the same whatever day the script runs: as at a real dealer, a few percent of the
-- fleet is calendar-overdue, instead of almost all of it with the commissioning date as anchor. A spread in 30.4-day
-- months, measured against calendar months, moved the share with the date and broke the guard below on 1 December 2026
-- and, in tools/demo_dates.sh, on 3 January 2027 (plan 12.1). Machines that have not
-- reached their first threshold keep the commissioning date. The named machines above are left exactly as they are.
INSERT INTO fleet.service_order (machine_id, maintenance_plan_id, warehouse_id, status, due_engine_hours, trigger_engine_hours,
                                 completed_engine_hours, completed_at, created_at)
SELECT m.id, mp.id, m.home_warehouse_id, 'completed', h.threshold, h.threshold, h.threshold, h.done_at, h.done_at - interval '2 days'
FROM fleet.machine m
JOIN fleet.maintenance_plan mp ON mp.model_id = m.model_id AND mp.interval_months IS NOT NULL
JOIN ref.operating_condition oc ON oc.id = m.operating_condition_id
CROSS JOIN LATERAL (SELECT round(mp.interval_hours * oc.interval_factor, 1) AS e,
                           (hashtextextended(m.vin || ':' || mp.id, 0) & 1023)::numeric / 1024 AS u) x
CROSS JOIN LATERAL (SELECT floor(m.current_engine_hours / x.e) * x.e AS threshold,
                           ((CASE WHEN x.u < 0.05
                                  THEN (current_date - make_interval(months => mp.interval_months))::date - (4 + floor(x.u / 0.05 * 30))::int
                                  ELSE (current_date - make_interval(months => mp.interval_months))::date
                                       + (4 + floor((x.u - 0.05) / 0.95
                                              * ((current_date - (current_date - make_interval(months => mp.interval_months))::date) - 8)))::int
                             END + time '10:00') AT TIME ZONE 'Europe/Vilnius') AS done_at) h
WHERE m.vin NOT IN ('LX901PNV2026', 'JD6R150VLN2019OVD', 'FT724KLP2024DEMO', 'FT724KLP2024DEMO2', 'FT724KLP2024DEMO3')
  AND m.vin NOT LIKE 'LX87PNVCL%'
  AND NOT EXISTS (SELECT 1 FROM fleet.service_order so WHERE so.machine_id = m.id AND so.maintenance_plan_id = mp.id)
  AND h.threshold > 0
ORDER BY m.id, mp.id;

-- The imported history names the work done (STAGE_7_PLAN 4.3, PR 7m2): each such order carries its plan's works, as a
-- draft does.
INSERT INTO fleet.service_order_work (service_order_id, service_work_id, norm_hours)
SELECT so.id, pw.service_work_id, w.norm_hours
FROM fleet.service_order so
JOIN fleet.maintenance_plan_work pw ON pw.maintenance_plan_id = so.maintenance_plan_id
JOIN fleet.service_work w ON w.id = pw.service_work_id
WHERE NOT EXISTS (SELECT 1 FROM fleet.service_order_work ow WHERE ow.service_order_id = so.id) ORDER BY 1, 2, 3;

-- The demo story, item 8 (STAGE_8_PLAN section 8 and 14.3, PR 8k1): the imported orders completed in the 52 weeks before
-- go-live carry their plan's kit, issued as ISSUE_SERVICE on the day of the service with the planned share recorded, so
-- the maintenance projection, its attach rate and its backtest (8g1b) have a history of planned kits to be measured against;
-- planned kits stay out of the statistical series. The legacy stock behind those issues is carried into the go-live count
-- as one correction per hub and part, entered before the issues, so every balance ends as it was.
INSERT INTO fleet.service_order_line (service_order_id, part_id, qty_required, qty_issued, qty_planned)
SELECT so.id, k.part_id, k.quantity, k.quantity, k.quantity
FROM fleet.service_order so
JOIN fleet.maintenance_plan_part k ON k.maintenance_plan_id = so.maintenance_plan_id
WHERE so.status = 'completed' AND so.completed_at >= (:'go_live'::date - 364)::timestamp AT TIME ZONE 'Europe/Vilnius'
  AND so.completed_at < (:'go_live'::date)::timestamp AT TIME ZONE 'Europe/Vilnius'
  AND NOT EXISTS (SELECT 1 FROM fleet.service_order_line l WHERE l.service_order_id = so.id)
ORDER BY so.id, k.part_id;
CREATE TEMP TABLE tmp_history_kit AS
SELECT l.id AS line_id, so.warehouse_id, l.part_id, l.qty_issued AS quantity, so.completed_at, so.id AS order_id
FROM fleet.service_order so JOIN fleet.service_order_line l ON l.service_order_id = so.id
WHERE so.status = 'completed' AND so.completed_at < (:'go_live'::date)::timestamp AT TIME ZONE 'Europe/Vilnius'
ORDER BY l.id;
SELECT inventory.record_planned_kit((SELECT array_agg(line_id ORDER BY line_id) FROM tmp_history_kit),
                                    (SELECT array_agg(quantity ORDER BY line_id) FROM tmp_history_kit));
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, note, adjustment_reason_id)
SELECT (:'go_live'::date + time '07:45') AT TIME ZONE 'Europe/Vilnius', h.warehouse_id, h.part_id, 'ADJUSTMENT_IN', sum(h.quantity),
       p.unit_cost, 'Legacy stock behind the ERP service history', (SELECT id FROM inventory.adjustment_reason WHERE code = 'COUNT_CORRECTION')
FROM tmp_history_kit h JOIN catalog.part p ON p.id = h.part_id
GROUP BY h.warehouse_id, h.part_id, p.unit_cost
ORDER BY h.warehouse_id, h.part_id;
INSERT INTO inventory.stock_movement (occurred_at, warehouse_id, part_id, movement_type_code, quantity, unit_cost, service_order_line_id,
                                      external_doc_ref, note)
SELECT h.completed_at, h.warehouse_id, h.part_id, 'ISSUE_SERVICE', h.quantity, p.unit_cost, h.line_id,
       'ERP-SO' || lpad(h.order_id::text, 7, '0'), 'ERP service history'
FROM tmp_history_kit h JOIN catalog.part p ON p.id = h.part_id
ORDER BY h.line_id;

-- The Fleet screens need every state: fail the load rather than demo an empty tab.
DO $$
DECLARE
    v_overdue_pct numeric;
BEGIN
    IF (SELECT count(DISTINCT status) FROM fleet.service_order) < 5
       OR NOT EXISTS (SELECT 1 FROM fleet.service_order WHERE status = 'draft' AND kit_reserved_at IS NULL)
       OR NOT EXISTS (SELECT 1 FROM fleet.service_order so JOIN fleet.service_order_line l ON l.service_order_id = so.id
                      WHERE so.status = 'draft' AND so.kit_reserved_at IS NOT NULL AND l.qty_reserved BETWEEN 0.001 AND l.qty_required - 0.001)
       OR NOT EXISTS (SELECT 1 FROM fleet.service_order so JOIN fleet.service_order_line l ON l.service_order_id = so.id
                      WHERE so.status = 'completed' AND l.qty_issued < l.qty_required)
       OR NOT EXISTS (SELECT 1 FROM fleet.machine WHERE vin IN ('JD6R150VLN2019OVD', 'FT724KLP2024DEMO', 'FT724KLP2024DEMO2', 'FT724KLP2024DEMO3')
                      HAVING count(*) = 4) THEN
        RAISE EXCEPTION 'T001: a Fleet demo state is missing (statuses, reserving, partial kit, shortfall or the named machines)';
    END IF;
    -- A believable due list: of the generated machines' plans without an open order, 5–10 % are calendar-overdue.
    SELECT round(100.0 * count(*) FILTER (WHERE coalesce(l.last_done, m.commissioned_on) + make_interval(months => mp.interval_months) < current_date)
                 / count(*), 1)
      INTO v_overdue_pct
    FROM fleet.machine m
    JOIN fleet.maintenance_plan mp ON mp.model_id = m.model_id AND mp.interval_months IS NOT NULL
    LEFT JOIN LATERAL (SELECT max(so.completed_at)::date AS last_done FROM fleet.service_order so
                       WHERE so.machine_id = m.id AND so.maintenance_plan_id = mp.id AND so.status = 'completed') l ON true
    WHERE m.vin NOT IN ('LX901PNV2026', 'JD6R150VLN2019OVD', 'FT724KLP2024DEMO', 'FT724KLP2024DEMO2', 'FT724KLP2024DEMO3')
      AND NOT EXISTS (SELECT 1 FROM fleet.service_order so WHERE so.machine_id = m.id AND so.maintenance_plan_id = mp.id
                      AND so.status IN ('draft', 'parts_reserved', 'in_progress'));
    IF v_overdue_pct NOT BETWEEN 5 AND 10 THEN
        RAISE EXCEPTION 'T001: % %% of the generated fleet is calendar-overdue, expected 5 to 10 %%', v_overdue_pct;
    END IF;
    RAISE NOTICE 'T001: % %% of the generated fleet is calendar-overdue', v_overdue_pct;
END $$;

-- Exceptional demand: planner flags the strongest 3-sigma outliers (US08)
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000009');
SELECT inventory.flag_exceptional_demand(c.movement_id, c.occurred_at,
       format('One-off bulk order (z = %s), fleet overhaul of a farming group', c.z_score), 'auto_3sigma')
FROM inventory.find_exceptional_demand_candidates(3, interval '24 months', 8) c
ORDER BY c.z_score DESC LIMIT 12;

-- ---------------------------------------------------------------------------
-- 9. Purchase orders (US13, US14): four-eyes approval, export, partial receipt
-- ---------------------------------------------------------------------------
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000002');   -- Rasa
INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
SELECT s.id, w.id, '00000000-0000-4000-8000-000000000002' FROM procurement.supplier s, inventory.warehouse w
WHERE s.code = 'JD-PD' AND w.code = 'VLN' RETURNING id AS po_big \gset
INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
SELECT :po_big, p.id, sp.moq * CASE WHEN u.code = 'L' THEN 10 ELSE 30 END
FROM catalog.part p JOIN procurement.supplier_part sp ON sp.part_id = p.id AND sp.is_preferred
JOIN ref.unit_of_measure u ON u.id = p.uom_id
WHERE p.oem_part_number IN ('RE900001', 'RE900002', 'RE900003', 'RE900004') ORDER BY 1, 2, 3;
SELECT procurement.submit_purchase_order(:po_big);
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000010');   -- Vida (sponsor) approves > EUR 5,000
SELECT procurement.approve_purchase_order(:po_big);
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000002');
SELECT procurement.export_purchase_order(:po_big);
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000008');   -- Rūta receives part of it in Vilnius
-- A goods receipt (ADR 0031) for half of the first two lines, through the one write path.
SELECT procurement.post_goods_receipt(po.supplier_id, po.warehouse_id, 'DN-T001-01',
                                      (SELECT array_agg(l.id ORDER BY l.id) FROM (SELECT id FROM procurement.purchase_order_line
                                                                                   WHERE purchase_order_id = :po_big ORDER BY id LIMIT 2) l),
                                      (SELECT array_agg(l.quantity / 2 ORDER BY l.id) FROM (SELECT id, quantity FROM procurement.purchase_order_line
                                                                                             WHERE purchase_order_id = :po_big ORDER BY id LIMIT 2) l))
FROM procurement.purchase_order po WHERE po.id = :po_big \gset gr_big_
-- Inventory posts it into stock as its consumer of GoodsReceiptPosted would (ADR 0031, PR 7q2).
SELECT inventory.post_goods_receipt(gr.received_at, gr.id, gr.number, gr.warehouse_id,
                                    array_agg(l.id ORDER BY l.id), array_agg(l.purchase_order_line_id ORDER BY l.id),
                                    array_agg(l.part_id ORDER BY l.id), array_agg(l.quantity ORDER BY l.id), array_agg(l.unit_cost ORDER BY l.id))
FROM procurement.goods_receipt gr JOIN procurement.goods_receipt_line l ON l.goods_receipt_id = gr.id
WHERE gr.id = :gr_big_post_goods_receipt
GROUP BY gr.id;


-- Small PO by Darius, released automatically at submit (at or below the EUR threshold, STAGE_7_PLAN 14.12: a release,
-- not a self-approval) and fully received in Kaunas by admin
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000003');
INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, created_by)
SELECT s.id, w.id, '00000000-0000-4000-8000-000000000003' FROM procurement.supplier s, inventory.warehouse w
WHERE s.code = 'AGCO-PD' AND w.code = 'KNS' ORDER BY 1, 2 RETURNING id AS po_small \gset
INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
SELECT :po_small, p.id, sp.moq FROM catalog.part p JOIN procurement.supplier_part sp ON sp.part_id = p.id AND sp.is_preferred
WHERE p.oem_part_number IN ('V900000001', 'F900001.010') ORDER BY 1, 2, 3;
SELECT procurement.submit_purchase_order(:po_small);
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000011');
SELECT procurement.post_goods_receipt(po.supplier_id, po.warehouse_id, NULL,
                                      (SELECT array_agg(l.id ORDER BY l.id) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = :po_small),
                                      (SELECT array_agg(l.quantity ORDER BY l.id) FROM procurement.purchase_order_line l WHERE l.purchase_order_id = :po_small))
FROM procurement.purchase_order po WHERE po.id = :po_small \gset gr_small_
SELECT inventory.post_goods_receipt(gr.received_at, gr.id, gr.number, gr.warehouse_id,
                                    array_agg(l.id ORDER BY l.id), array_agg(l.purchase_order_line_id ORDER BY l.id),
                                    array_agg(l.part_id ORDER BY l.id), array_agg(l.quantity ORDER BY l.id), array_agg(l.unit_cost ORDER BY l.id))
FROM procurement.goods_receipt gr JOIN procurement.goods_receipt_line l ON l.goods_receipt_id = gr.id
WHERE gr.id = :gr_small_post_goods_receipt
GROUP BY gr.id;


-- Urgent harvest order (US16), left pending approval
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000001');   -- Tomas
INSERT INTO procurement.purchase_order (supplier_id, warehouse_id, is_urgent, urgent_reason, created_by)
SELECT s.id, w.id, true, 'Urgent Harvest Dispatch: Lexion breakdown, customer CUST-000017', '00000000-0000-4000-8000-000000000001'
FROM procurement.supplier s, inventory.warehouse w WHERE s.code = 'CLAAS-PL' AND w.code = 'PNV' RETURNING id AS po_urgent \gset
INSERT INTO procurement.purchase_order_line (purchase_order_id, part_id, quantity)
SELECT :po_urgent, p.id, 2 FROM catalog.part p WHERE p.oem_part_number = '0006673220' ORDER BY 1, 2, 3;
SELECT procurement.submit_purchase_order(:po_urgent);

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

-- Consolidated draft POs from purchase recommendations: submit and approve some.
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000009');
SELECT procurement.submit_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'draft' AND po.id % 2 = 1 AND EXISTS (SELECT 1 FROM procurement.purchase_order_line l WHERE l.purchase_order_id = po.id)
ORDER BY po.id;
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000010');
SELECT procurement.approve_purchase_order(po.id) FROM procurement.purchase_order po
WHERE po.status = 'pending_approval' AND NOT po.is_urgent AND po.id % 3 <> 0 ORDER BY po.id;

-- GDPR: the former employee is anonymised by the administrator.
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000011');
SELECT iam.anonymise_employee('00000000-0000-4000-8000-000000000012');

-- Fleet's copy of the catalogue (STAGE_6_PLAN 5.2), as if every PartCatalogChanged had been delivered: the parts above
-- were written by SQL, so no event exists for them.
INSERT INTO fleet.part_snapshot (part_id, brand_code, oem_part_number, description, unit_of_measure, is_active, source_occurred_at)
SELECT p.id, b.code, p.oem_part_number, p.description, u.code, NOT p.is_archived, now()
FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id JOIN ref.unit_of_measure u ON u.id = p.uom_id ORDER BY 1, 2, 3, 4, 5, 6, 7;

-- Part manufacturers (STAGE_7_PLAN 3.1, PR 7h3): three makers; the oil filters of John Deere are made by MANN+HUMMEL.
INSERT INTO catalog.manufacturer (code, name, country_code, website) VALUES
    ('MANN', 'MANN+HUMMEL', 'DE', 'https://www.mann-hummel.com'),
    ('BOSCH', 'Robert Bosch', 'DE', 'https://www.bosch.com'),
    ('DONALDSON', 'Donaldson', 'US', 'https://www.donaldson.com');
UPDATE catalog.part SET manufacturer_id = (SELECT id FROM catalog.manufacturer WHERE code = 'MANN')
 WHERE brand_id = (SELECT id FROM catalog.brand WHERE code = 'JD')
   AND category_id = (SELECT id FROM ref.part_category WHERE code = 'OIL_FILTER');

-- Fleet's and Identity's copies of the brands (STAGE_7_PLAN 3.2), as if inventory.brand-catalog-publish had run; dated
-- at the epoch, so any real BrandCatalogChanged is newer.
INSERT INTO fleet.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at)
SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ORDER BY 1, 2, 3, 4 ON CONFLICT (brand_id) DO NOTHING;
INSERT INTO iam.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at)
SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ORDER BY 1, 2, 3, 4 ON CONFLICT (brand_id) DO NOTHING;
-- Procurement's brand copy (#53): the brand scope of purchase orders compares brand ids.
INSERT INTO procurement.brand_snapshot (brand_id, code, name, is_archived, source_occurred_at)
SELECT id, code, name, is_archived, 'epoch' FROM catalog.brand ORDER BY 1, 2, 3, 4 ON CONFLICT (brand_id) DO NOTHING;
-- Procurement's part copy (PR 7o2), as if inventory.part-catalog-publish had run: without it every order line has no
-- brand (-1), so the brand scope of purchase orders refused every brand manager and the #53 assertions held vacuously.
INSERT INTO procurement.part_snapshot (part_id, brand_code, oem_part_number, description, is_active, source_occurred_at)
SELECT p.id, b.code, p.oem_part_number, p.description, NOT p.is_archived, 'epoch'
FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (part_id) DO NOTHING;

-- Inventory's expected receipts (X13, PR 7p2), as if every PurchaseOrderReleased had been delivered: the purchase orders
-- above were released by SQL, so their events never reached Inventory. Same function and revision as the consumer.
SELECT inventory.apply_purchase_order_released(now(), po.id, po.number, po.supplier_id, po.warehouse_id, po.expected_arrival_date,
                                               po.revision, array_agg(l.id ORDER BY l.part_id), array_agg(l.part_id ORDER BY l.part_id),
                                               array_agg(l.quantity - l.received_qty ORDER BY l.part_id))
FROM procurement.purchase_order po JOIN procurement.purchase_order_line l ON l.purchase_order_id = po.id
WHERE po.status IN ('approved', 'exported', 'partially_received')
GROUP BY po.id
ORDER BY po.id;

-- Service works (STAGE_7_PLAN 3.5, PR 7m1): a pre-season inspection for any machine, and an engine oil change for every
-- CLAAS machine with its standard kit from Fleet's part copy. The maintenance plans' works follow in 7m2.
INSERT INTO fleet.service_work (code, name, norm_hours, model_id, brand_id) VALUES
    ('INSP-PRESEASON', 'Pre-season inspection', 1.50, NULL, NULL),
    ('CL-ENG-OIL', 'Engine oil and filter change (CLAAS)', 1.75, NULL, (SELECT id FROM catalog.brand WHERE code = 'CLAAS'));
INSERT INTO fleet.service_work_part (service_work_id, part_id, quantity)
SELECT w.id, s.part_id, k.quantity
FROM fleet.service_work w
JOIN (VALUES ('0011534571', 1::numeric), ('0001970050', 18::numeric)) AS k (oem, quantity) ON true
JOIN fleet.part_snapshot s ON s.brand_code = 'CLAAS' AND s.oem_part_number = k.oem
WHERE w.code = 'CL-ENG-OIL' ORDER BY 1, 2, 3;

-- Fleet's and Identity's copies of the warehouses and Inventory's projection of Fleet's hub references (ADR 0029), as if
-- inventory.warehouse-catalog-publish and fleet.hub-reference-publish had run; dated at the epoch, so any real event is newer.
INSERT INTO fleet.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
SELECT id, code, name, is_central_hub, is_archived, 'epoch' FROM inventory.warehouse ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (warehouse_id) DO NOTHING;
INSERT INTO iam.warehouse_snapshot (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at)
SELECT id, code, name, is_central_hub, is_archived, 'epoch' FROM inventory.warehouse ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (warehouse_id) DO NOTHING;
-- Procurement's copy too (PR 7o1a): purchase orders and receipts name their hub from it (found by the 7s layout check).
INSERT INTO procurement.warehouse_snapshot (warehouse_id, code, name, is_archived, source_occurred_at)
SELECT id, code, name, is_archived, 'epoch' FROM inventory.warehouse ORDER BY 1, 2, 3, 4 ON CONFLICT (warehouse_id) DO NOTHING;
-- Forecasting's copies (ADR 0034, PRs 8c2a and 8c2b), as if inventory.part-catalog-publish,
-- inventory.warehouse-catalog-publish and procurement.lead-time-publish had run; dated at the epoch, so any real event is
-- newer. The demand weeks and the demand keys need no fill: their triggers marked them, and inventory.demand-publish sends them.
INSERT INTO forecast.part_snapshot (part_id, brand_id, brand_code, oem_part_number, description, unit_of_measure, is_active, category_code, source_occurred_at)
SELECT p.id, p.brand_id, b.code, p.oem_part_number, p.description, u.code, NOT p.is_archived, c.code, 'epoch'
FROM catalog.part p JOIN catalog.brand b ON b.id = p.brand_id JOIN ref.unit_of_measure u ON u.id = p.uom_id
LEFT JOIN ref.part_category c ON c.id = p.category_id
ORDER BY 1, 2, 3, 4, 5, 6, 7, 8 ON CONFLICT (part_id) DO NOTHING;
INSERT INTO forecast.warehouse_copy (warehouse_id, code, name, is_central_hub, is_archived, source_occurred_at, routes_occurred_at)
SELECT id, code, name, is_central_hub, is_archived, 'epoch', 'epoch' FROM inventory.warehouse ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (warehouse_id) DO NOTHING;
INSERT INTO forecast.route_copy (from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur)
SELECT from_warehouse_id, to_warehouse_id, distance_km, transit_hours, transport_cost_eur FROM inventory.warehouse_route
WHERE NOT is_archived ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (from_warehouse_id, to_warehouse_id) DO NOTHING;
INSERT INTO forecast.primary_supplier_copy (part_id, supplier_id, lead_time_days, moq, pack_size, unit_price, currency_code, source_occurred_at)
SELECT sp.part_id, sp.supplier_id, sp.lead_time_days, sp.moq, sp.pack_size, pr.unit_price, pr.currency_code, 'epoch'
FROM procurement.supplier_part sp
LEFT JOIN LATERAL (SELECT x.unit_price, x.currency_code FROM procurement.supplier_price x
                   WHERE x.supplier_part_id = sp.id AND x.valid_from <= current_date ORDER BY x.valid_from DESC LIMIT 1) pr ON true
WHERE sp.is_preferred AND NOT sp.is_archived
ORDER BY 1, 2, 3, 4, 5, 6, 7 ON CONFLICT (part_id) DO NOTHING;
INSERT INTO forecast.lead_time_default_copy (id, default_lead_time_days, source_occurred_at)
SELECT 1, default_lead_time_days, 'epoch' FROM procurement.lead_time_policy ORDER BY 1, 2 ON CONFLICT (id) DO NOTHING;
-- The routes are copied above, so nothing is left for inventory.demand-publish to send. The demo refresh restores the seed
-- routes after the route trigger exists and would otherwise leave marks a plain load does not (DemoRefreshTests).
DELETE FROM inventory.route_publication;
INSERT INTO inventory.fleet_hub_reference (record_kind, record_id, warehouse_id, is_open, source_occurred_at)
SELECT 'machine', id, home_warehouse_id, status = 'active', 'epoch'::timestamptz FROM fleet.machine
UNION ALL
SELECT 'service_order', id, warehouse_id, status IN ('draft', 'parts_reserved', 'in_progress'), 'epoch' FROM fleet.service_order
 ORDER BY 2, 3, 4, 5 ON CONFLICT (record_kind, record_id) DO NOTHING;

-- Inventory's employee copy (ADR 0029 amendment 2), as if identity.employee-publish had run after the anonymisation above.
INSERT INTO inventory.employee_snapshot (employee_id, code, display_name, is_active, account_id, source_occurred_at)
SELECT e.id, e.code, e.full_name, NOT e.is_archived AND e.anonymised_at IS NULL, u.id, 'epoch'
FROM iam.employee e LEFT JOIN iam.app_user u ON u.employee_id = e.id
 ORDER BY 1, 2, 3, 4, 5 ON CONFLICT (employee_id) DO NOTHING;

-- Supplier contact persons (ADR 0030 amendment, masked for users without Procurement.Supplier.ViewPersonalData): the one
-- catalogue the demo left empty (#317, found by the guard below). Synthetic people at the demo suppliers.
SELECT pg_temp.t001_act_as('00000000-0000-4000-8000-000000000011');
INSERT INTO procurement.supplier_contact (supplier_id, full_name, job_title, email, phone, note)
SELECT s.id, c.full_name, c.job_title, c.email, c.phone, c.note
FROM (VALUES ('CLAAS-PL', 'Anna Becker',     'Key account manager', 'anna.becker@claas-parts.example',   '+49 5247 120 001', 'Orders above the approval threshold'),
             ('JD-PD',    'Lukas Hoffmann',  'Order desk',          'lukas.hoffmann@jd-parts.example',   '+49 621 829 002',  NULL),
             ('AGCO-PD',  'Marta Kowalska',  'Regional sales',      'marta.kowalska@agco-parts.example', '+48 22 330 0003',  'Baltic region')) AS c (code, full_name, job_title, email, phone, note)
JOIN procurement.supplier s ON s.code = c.code
ORDER BY s.id, c.full_name;

-- Stage 7 guards (#317, STAGE_7_PLAN section 7): every catalogue has demo rows, and every demo user's rights, derived from
-- the position and the assignments that grant scope (ADR 0026), are those of the README's demo users table. The
-- administrators' "every hub" and the superadministrator's "every brand" come from permissions, not assignments.
DO $$
DECLARE
    v_empty text;
    v_wrong text;
BEGIN
    SELECT string_agg(t.name, ', ' ORDER BY t.name) INTO v_empty
    FROM (VALUES ('catalog.brand', (SELECT count(*) FROM catalog.brand)),
                 ('catalog.manufacturer', (SELECT count(*) FROM catalog.manufacturer)),
                 ('catalog.part', (SELECT count(*) FROM catalog.part)),
                 ('catalog.part_analogue', (SELECT count(*) FROM catalog.part_analogue)),
                 ('inventory.warehouse', (SELECT count(*) FROM inventory.warehouse)),
                 ('inventory.warehouse_route', (SELECT count(*) FROM inventory.warehouse_route)),
                 ('inventory.adjustment_reason', (SELECT count(*) FROM inventory.adjustment_reason)),
                 ('procurement.supplier', (SELECT count(*) FROM procurement.supplier)),
                 ('procurement.supplier_part', (SELECT count(*) FROM procurement.supplier_part)),
                 ('procurement.supplier_price', (SELECT count(*) FROM procurement.supplier_price)),
                 ('procurement.supplier_contact', (SELECT count(*) FROM procurement.supplier_contact)),
                 ('procurement.approval_threshold', (SELECT count(*) FROM procurement.approval_threshold)),
                 ('fleet.customer', (SELECT count(*) FROM fleet.customer)),
                 ('fleet.machine_model', (SELECT count(*) FROM fleet.machine_model)),
                 ('fleet.machine', (SELECT count(*) FROM fleet.machine)),
                 ('fleet.service_work', (SELECT count(*) FROM fleet.service_work)),
                 ('iam.position', (SELECT count(*) FROM iam.position)),
                 ('iam.employee', (SELECT count(*) FROM iam.employee))) AS t (name, n)
    WHERE t.n = 0;
    IF v_empty IS NOT NULL THEN
        RAISE EXCEPTION 'T001: catalogues without demo rows: %', v_empty;
    END IF;

    WITH expected (user_name, roles, brands, hubs) AS (VALUES
        ('tomas.radzevicius',     'BRAND_MANAGER',         'CLAAS,LEMKEN',       ''),
        ('rasa.kazlauskiene',     'BRAND_MANAGER',         'JD,VAD',             ''),
        ('darius.petraitis',      'BRAND_MANAGER,SPONSOR', 'CASE,FENDT,MF,NH',   ''),
        ('mantas.petrauskas',     'SERVICE_ENGINEER',      '',                   'PNV'),
        ('jonas.balciunas',       'SERVICE_ENGINEER',      '',                   'KNS'),
        ('egle.stankeviciute',    'WAREHOUSE_KEEPER',      '',                   'KLP'),
        ('lukas.vaitkus',         'WAREHOUSE_KEEPER',      '',                   'PNV'),
        ('ruta.jankauskaite',     'WAREHOUSE_KEEPER',      '',                   'VLN'),
        ('ignas.zukauskas',       'INVENTORY_PLANNER',     '',                   ''),
        ('vida.mockute',          'SPONSOR',               '',                   ''),
        ('admin.smartspare',      'ADMINISTRATOR',         '',                   ''),
        ('superadmin.smartspare', 'SUPERADMINISTRATOR',    '',                   '')
    ), actual AS (
        SELECT u.user_name::text AS user_name,
               coalesce((SELECT string_agg(r.code, ',' ORDER BY r.code) FROM iam.position_role pr JOIN iam.role r ON r.id = pr.role_id
                         WHERE pr.position_id = e.position_id), '') AS roles,
               coalesce((SELECT string_agg(b.code, ',' ORDER BY b.code) FROM iam.employee_responsibility er
                         JOIN ref.assignment_role ar ON ar.record_kind = er.record_kind AND ar.code = er.assignment_role AND ar.grants_scope
                         JOIN catalog.brand b ON b.id = er.record_id
                         WHERE er.employee_id = e.id AND er.record_kind = 'brand'), '') AS brands,
               coalesce((SELECT string_agg(DISTINCT w.code, ',' ORDER BY w.code) FROM iam.employee_responsibility er
                         JOIN ref.assignment_role ar ON ar.record_kind = er.record_kind AND ar.code = er.assignment_role AND ar.grants_scope
                         JOIN inventory.warehouse w ON w.id = er.record_id
                         WHERE er.employee_id = e.id AND er.record_kind = 'warehouse'), '') AS hubs
        FROM iam.app_user u JOIN iam.employee e ON e.id = u.employee_id
        WHERE u.is_active AND NOT e.is_archived
    )
    SELECT string_agg(coalesce(x.user_name, a.user_name), ', ' ORDER BY coalesce(x.user_name, a.user_name)) INTO v_wrong
    FROM expected x FULL JOIN actual a ON a.user_name = x.user_name
    WHERE (x.roles, x.brands, x.hubs) IS DISTINCT FROM (a.roles, a.brands, a.hubs);
    IF v_wrong IS NOT NULL THEN
        RAISE EXCEPTION 'T001: rights differ from the README demo users table for: %', v_wrong;
    END IF;
END $$;

-- The demo story is date-proof (STAGE_8_PLAN section 8, PR 8k1): the 12-week forecast horizon from next Monday overlaps a
-- seasonal peak of the showcase parts or the PNV maintenance cluster, whatever day the script runs, and each story element
-- is there.
DO $$
DECLARE
    v_missing text;
BEGIN
    SELECT string_agg(t.name, ', ' ORDER BY t.name) INTO v_missing
    FROM (VALUES ('showcase series', (SELECT count(*) FROM tmp_series WHERE peak_from IS NOT NULL)),
                 ('superseded filter', (SELECT count(*) FROM catalog.part_analogue WHERE link_type = 'supersedes' AND note LIKE '%demo story (8k)')),
                 ('interchangeable pair', (SELECT count(*) FROM catalog.part_analogue WHERE link_type = 'interchangeable' AND note LIKE '%demo story (8k)')),
                 ('PNV maintenance cluster', (SELECT count(*) FROM fleet.machine m
                                              WHERE m.vin LIKE 'LX87PNVCL%' AND (500 - m.current_engine_hours) / 2.0 BETWEEN 14 AND 42)
                                             / 12),
                 ('service history with kits', (SELECT count(*) FROM inventory.stock_movement
                                                WHERE movement_type_code = 'ISSUE_SERVICE' AND note = 'ERP service history')),
                 ('flagged exceptional demand', (SELECT count(*) FROM inventory.demand_exception))) AS t (name, n)
    WHERE t.n = 0;
    IF v_missing IS NOT NULL THEN
        RAISE EXCEPTION 'T001: demo story elements missing: %', v_missing;
    END IF;
    IF NOT EXISTS (SELECT 1 FROM generate_series(1, 12) h
                   JOIN tmp_series s ON extract(week FROM date_trunc('week', current_date)::date + 7 * h) BETWEEN s.peak_from AND s.peak_to)
       AND NOT EXISTS (SELECT 1 FROM fleet.machine m WHERE m.vin LIKE 'LX87PNVCL%' AND (500 - m.current_engine_hours) / 2.0 BETWEEN 0 AND 84) THEN
        RAISE EXCEPTION 'T001: the 12-week horizon from next Monday overlaps no seasonal peak and no maintenance cluster';
    END IF;
END $$;

SELECT pg_temp.t001_act_as(NULL);
CALL mart.refresh_all();
COMMIT;

SET client_min_messages = error;
ANALYZE;
RESET client_min_messages;

-- Summary
SELECT 'parts' AS item, count(*) FROM catalog.part
UNION ALL SELECT 'warehouse_parts (series)', count(*) FROM inventory.warehouse_part
UNION ALL SELECT 'stock movements', count(*) FROM inventory.stock_movement
UNION ALL SELECT 'fleet part snapshots', count(*) FROM fleet.part_snapshot
UNION ALL SELECT 'procurement part snapshots', count(*) FROM procurement.part_snapshot
UNION ALL SELECT 'procurement warehouse snapshots', count(*) FROM procurement.warehouse_snapshot
UNION ALL SELECT 'expected receipts', count(*) FROM inventory.expected_receipt
UNION ALL SELECT 'goods receipts', count(*) FROM procurement.goods_receipt
UNION ALL SELECT 'machines', count(*) FROM fleet.machine
UNION ALL SELECT 'service works', count(*) FROM fleet.service_work
UNION ALL SELECT 'engine-hour readings', count(*) FROM fleet.engine_hours_reading
UNION ALL SELECT 'service orders', count(*) FROM fleet.service_order
UNION ALL SELECT 'reservations', count(*) FROM inventory.stock_reservation
UNION ALL SELECT 'transfer orders', count(*) FROM inventory.transfer_order
UNION ALL SELECT 'purchase orders', count(*) FROM procurement.purchase_order
UNION ALL SELECT 'forecast values', count(*) FROM forecast.demand_forecast
UNION ALL SELECT 'recommendations', count(*) FROM forecast.recommendation
UNION ALL SELECT 'audit records', count(*) FROM audit.audit_log
UNION ALL SELECT 'import batches', count(*) FROM raw.import_batch;
