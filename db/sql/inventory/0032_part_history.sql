-- =============================================================================
-- Inventory 0032 — the parts catalogue's history is allow-listed (correctness fix, STAGE_7_PLAN 12.1).
-- PR 7i1 moved catalog.part onto the shared catalogue mechanism, which maps GET /parts/{id}/history, but never added the
-- table to audit.history_table, so audit.record_history refused it (42501) and the endpoint answered 500 for every
-- caller. Found by the endpoint smoke test (EndpointSmokeTests). catalog.part has carried its audit trigger since V015.
-- =============================================================================

INSERT INTO audit.history_table (table_name) VALUES ('catalog.part') ON CONFLICT DO NOTHING;
