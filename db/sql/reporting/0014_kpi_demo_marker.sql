-- =============================================================================
-- Reporting 0014 — whether this database holds the demo dataset (#649).
-- The KPI dashboard labels KPI-04 and KPI-05 "Demo data" when their figures rest on generated data. The demo dataset
-- (db/testdata/T001__demo_dataset.sql) registers its catalogue and its demand history as import batches whose file hash is
-- the SHA-256 of a fixed text, so the marker comes with the data and goes with it: no deployment setting has to be kept in
-- step, every database that was loaded with T001 has it, and a database with real imports only has none (a real file never
-- has this hash). The application cannot delete an import batch. Decisions made by people on top of the demo dataset still
-- rest on generated demand and stock, so the marker stays true for them.
-- T03 runs on the demo dataset and fails if the hashes and this function ever disagree.
-- SECURITY DEFINER: the reporting role reads no table of the raw layer; it learns only this one fact.
-- =============================================================================

CREATE FUNCTION mart.holds_demo_data() RETURNS boolean
LANGUAGE sql STABLE SECURITY DEFINER SET search_path = pg_catalog, pg_temp AS $$
    SELECT EXISTS (SELECT 1 FROM raw.import_batch b
                   WHERE b.file_sha256 IN (encode(sha256('demo-catalogue-v1'::bytea), 'hex'),
                                           encode(sha256('demo-history-v1'::bytea), 'hex')))
$$;
COMMENT ON FUNCTION mart.holds_demo_data() IS
    'True when the demo dataset (T001) is loaded: its import batches carry fixed file hashes. The KPI dashboard labels KPI-04 and KPI-05 with it.';

REVOKE EXECUTE ON FUNCTION mart.holds_demo_data() FROM PUBLIC;
GRANT EXECUTE ON FUNCTION mart.holds_demo_data() TO app_read;
