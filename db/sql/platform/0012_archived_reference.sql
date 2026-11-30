-- =============================================================================
-- Platform 0012 — one sentence for an archived reference (STAGE_7_PLAN 4.1 and 14.9, PR 7n1).
-- A document write that chooses an archived catalogue record is refused with SS500 in the API and in the database.
-- util.raise_archived_reference raises the sentence of its C# twin SharedKernel CatalogErrors.ArchivedReference,
-- "The <what> <code> is archived and cannot be chosen.", so both answer with the same code and words; a parity test
-- compares them case by case. Every module's document trigger calls it.
-- =============================================================================

CREATE FUNCTION util.raise_archived_reference(p_what text, p_code text) RETURNS void
LANGUAGE plpgsql SET search_path = pg_catalog, pg_temp AS $$
BEGIN
    RAISE EXCEPTION 'The % % is archived and cannot be chosen.', p_what, p_code USING ERRCODE = 'SS500';
END $$;
COMMENT ON FUNCTION util.raise_archived_reference(text, text) IS
    'Raises SS500 "The <what> <code> is archived and cannot be chosen." for a document write that chooses an archived record; the C# twin is CatalogErrors.ArchivedReference (STAGE_7_PLAN 4.1).';
REVOKE EXECUTE ON FUNCTION util.raise_archived_reference(text, text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION util.raise_archived_reference(text, text) TO app_write, app_admin;
