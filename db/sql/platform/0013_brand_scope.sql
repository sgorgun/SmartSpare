-- =============================================================================
-- Platform 0013 — brand scope in the database too (#53; STAGE_7_PLAN 12.1, the fourth "API checked, database did not").
-- Brand-scoped actions (approve and cancel a transfer or a purchase order, decide a recommendation) were checked by the
-- API only (BrandScopedActionHandler); the SQL functions checked the permission but not the brands. The session context
-- now carries the user's brand scope as app.brand_ids (the ss:brand claims, set by SessionContextInterceptor), and
-- util.require_brand_scope repeats the API's rule:
--   * with the action's "any brand" permission (e.g. Inventory.Transfer.ApproveAnyBrand) every document passes;
--   * otherwise the document must have lines and every line's brand must be among the user's brands;
--   * else SS301 with the API's sentence: "Every part of the <document> must belong to one of your brands."
-- The caller checks the action's own permission first (util.require_permission), as the API's requirement does.
-- =============================================================================

CREATE FUNCTION util.current_brand_ids() RETURNS smallint[]
LANGUAGE sql STABLE AS $$
    SELECT coalesce(string_to_array(nullif(current_setting('app.brand_ids', true), ''), ',')::smallint[], '{}')
$$;
COMMENT ON FUNCTION util.current_brand_ids() IS
    'Brand ids of the application user''s brand scope (GUC app.brand_ids set by the EF Core interceptor from the ss:brand claims, #53); empty without any.';

CREATE FUNCTION util.require_brand_scope(p_any_brand_permission text, p_brand_ids smallint[], p_document text DEFAULT 'document')
RETURNS void
LANGUAGE plpgsql STABLE AS $$
BEGIN
    IF p_any_brand_permission = ANY (util.current_app_permissions()) THEN
        RETURN;
    END IF;
    IF cardinality(p_brand_ids) > 0 AND p_brand_ids <@ util.current_brand_ids() THEN
        RETURN;
    END IF;
    RAISE EXCEPTION 'Every part of the % must belong to one of your brands.', p_document USING ERRCODE = 'SS301';
END $$;
COMMENT ON FUNCTION util.require_brand_scope(text, smallint[], text) IS
    'The database twin of the API''s brand scope (#53): passes with the "any brand" permission or when every brand of the document is in app.brand_ids; otherwise SS301.';

REVOKE EXECUTE ON FUNCTION util.current_brand_ids(), util.require_brand_scope(text, smallint[], text) FROM PUBLIC;
GRANT EXECUTE ON FUNCTION util.current_brand_ids(), util.require_brand_scope(text, smallint[], text) TO app_write;
