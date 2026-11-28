-- =============================================================================
-- Platform seed — ISO 4217 currencies that prices and purchase orders may use (ADR 0030, PR 7k1). Idempotent.
-- No exchange rates: a purchase order has one currency and takes only prices in it.
-- =============================================================================

INSERT INTO ref.currency (code, name, minor_units) VALUES
    ('EUR', 'Euro', 2),
    ('USD', 'US dollar', 2),
    ('GBP', 'Pound sterling', 2),
    ('PLN', 'Polish zloty', 2),
    ('SEK', 'Swedish krona', 2),
    ('DKK', 'Danish krone', 2),
    ('NOK', 'Norwegian krone', 2),
    ('CHF', 'Swiss franc', 2),
    ('CZK', 'Czech koruna', 2),
    ('HUF', 'Hungarian forint', 2)
ON CONFLICT (code) DO UPDATE SET name = EXCLUDED.name, minor_units = EXCLUDED.minor_units;

GRANT SELECT ON ref.currency TO app_read, app_ml;
