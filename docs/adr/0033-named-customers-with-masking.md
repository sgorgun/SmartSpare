# ADR 0033: Named customers with masking

- Status: Accepted
- Date: 2026-12-01
- Relates to: the business analysis (BA_Gorgun_Sergei, section 2.8 "Data Privacy (GDPR)"), [STAGE_7_PLAN.md](../stage-7/STAGE_7_PLAN.md) sections 3.5, 14.5, 14.6 and 14.7, [ADR 0025](0025-generic-master-data-mechanism.md) (personal-data amendments), [ADR 0028](0028-permissions-model.md), [ADR 0030](0030-supplier-prices-currency-and-lead-times.md) (contact persons), `docs/requirements/REQUIREMENTS.md` (PR 7t)

## Context

Section 2.8 of the business analysis states: "Farm owners in machinery records are stored only as pseudonymised customer IDs." The database of stages 1–6 followed it: `fleet.customer` held a customer code and an ERP reference hash, never a name.

Stage 7 made customers a catalogue (plan 3.5) and gave them a name (PR 7l1b, #247). This relaxes a GDPR requirement of the BA, so it is recorded here as a decision of its own rather than only in the plan (14.5 to 14.7).

**Why names are needed.** Service engineers contact the customer: they arrange the visit for a due maintenance, confirm the machine's location and agree when the kit is fitted (UC02). A customer code alone cannot be called. The ERP holds the names, but the engineer works in SmartSpare on a tablet in the field, and a round trip to another system for every visit is the manual reconciliation the BA sets out to remove.

## Decision

1. **Customers carry a name and a kind.** The kind is `company` or `individual`.
   - A **company's** name is not personal data and is shown as it is.
   - An **individual's** name (a private farmer) is personal data.
2. **A separate permission to see personal data.**
   - `Fleet.Customer.ViewPersonalData` shows an individual's name unmasked (ADR 0028: permissions in code, roles as data).
   - Default holders: service engineers and administrators, who contact customers; the Superadministrator holds it through "every permission". Every role keeps `Fleet.Customer.View`.
   - Creating or changing a customer needs the permission as well, in the API and in the database.
3. **Masked everywhere a name leaves.** Without the permission, an individual is shown as the code and initials, for example "CUST-000142 · J. P." (one masking rule, plan 14.7). The rule holds in every place a name can leave:
   - API responses and lookups (`SharedKernel.PersonalData`);
   - CSV exports of the catalogue;
   - the database view `fleet.v_customer` (`util.mask_name`, `fleet.sees_customer_personal_data`);
   - the record history.

   Search matches only the code for a caller without the permission, so a name cannot be guessed by searching.
4. **Kept out of the audit trail and the events.** The name and the ERP hash are excluded from `audit.trg_row_audit` and from every integration event, so anonymisation leaves nothing behind in the audit log, an outbox or an inbox.
5. **Anonymisation on request.** `Fleet.Customer.Anonymise` (default: administrators) erases a private farmer's personal data (GDPR Art. 17): the name becomes "Anonymised Customer", the ERP hash is cleared and `anonymised_at` is set. Ids and history stay, so machines and service orders keep their links. A company is refused (`Fleet.CustomerNotIndividual`, SS504), because its name is not personal data.
6. **The reporting role sees initials only.** `app_read` holds no column grant on the name or the ERP hash. It reads customers through `fleet.v_customer`, which masks for a session without the permission. `util.v_privilege_findings` lists the name among the personal columns it checks (`reporting/0009`) and reports any grant that would expose it.

## Consequences

- The BA's statement in section 2.8 is superseded for customers. `docs/requirements/REQUIREMENTS.md` (PR 7t) keeps the BA text verbatim and names this ADR in its "Changed by" column.
- Employees and supplier contact persons are unaffected: employees were always named (legal basis Art. 6(1)(b) and (f) in the BA), and contact persons follow the same masking rule (ADR 0030 amendment).
- The legal basis for customer names is the dealer's contract with the customer and its legitimate interest in servicing the customer's machines (GDPR Art. 6(1)(b) and (f)). The thesis states this together with the BA's original choice and the reason it changed.
- The demo data names companies and individuals (T001), so the masking is visible in the demo: a keeper or a planner sees "CUST-000142 · J. P.", and a service engineer sees the name.
- Verification: the catalogue's API tests for the masked and the unmasked caller (`CustomerCatalogTests`); SQL assertions in `T03_security_privileges.sql` for the column grant, the masking view for both kinds and both callers, the permission needed to write and to anonymise; the golden access matrix; `util.v_privilege_findings` empty in CI.
