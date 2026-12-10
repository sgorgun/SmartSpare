# Best practices for API clients

Ten rules for a client that keeps working when the network fails, two people edit the same record, or the API grows.
Each links the concept page that explains why.

1. **Hold a session, not a password.** Sign in once through `/bff/login`, keep the cookie jar, and sign out when done.
   Store no password and no cookie anywhere shared. On a 401, sign in again
   ([authentication](../concepts/authentication.md#security-notes-for-clients)).
2. **Fetch the antiforgery token after sign-in,** and again whenever a write answers 400 `SS-AUTH-002`
   ([authentication](../concepts/authentication.md#every-request-after-sign-in)).
3. **Branch on `code`, show `detail`, keep `traceId`.** The code is stable; the detail is written for the user; the trace
   id lets support find the request. Never parse `title` or `detail` ([errors](../concepts/errors.md)).
4. **Send `If-Match` with every update** you made from a record you read, and on 409
   `Database.ConcurrencyConflict` read again and let the user decide. Never retry an update with a fresh version blindly
   ([idempotency](../concepts/idempotency.md#optimistic-concurrency-etag-and-if-match)).
5. **Read before you repeat a write whose answer was lost.** Reads are safe to repeat; actions refuse a repeat with 409
   `SS300`; creates have no idempotency key yet, so search before creating again
   ([idempotency](../concepts/idempotency.md#guidance-for-clients)).
6. **Use the allowed actions.** Transfers, service orders and purchase orders return `allowedActions`: offer only those
   steps, and the 409 and 403 answers become rare ([asynchronous operations](../concepts/asynchronous-operations.md)).
7. **Page until the end, with the default order.** Stop on an empty page or at `totalCount`; keep the page size at or
   below the maximum; for the audit ledger follow `nextCursor`. For a full export use the catalogue's CSV
   ([pagination](../concepts/pagination.md)).
8. **Respect 429.** Wait for `Retry-After` (or the rest of the minute) and repeat once. Imports are limited to 5 a minute:
   batch rows into one file instead of many small files ([rate limits](../concepts/rate-limits.md)).
9. **Poll long work, do not wait on it.** Start a forecast run, keep the `Location`, and poll it every few seconds until
   `Succeeded` or `Failed`. After a decision that another module fulfils, expect "awaiting fulfilment" for a moment
   ([asynchronous operations](../concepts/asynchronous-operations.md#the-forecast-run-asynchronous-request-reply)).
10. **Expect the API to grow.** Ignore response fields you do not know, accept new enumeration values, and read the
    CHANGELOG's "Breaking changes" before an upgrade ([versioning](../concepts/versioning.md)).

**Before you go live:** run the [integration tutorial](integration-tutorial.md) against your environment, then check your
error handling against the recorded error cases of the operations you call ([examples](../examples/README.md)).
