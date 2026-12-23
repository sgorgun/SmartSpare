# Authentication and authorization

How a client proves who it is, how the API decides what it may do, and what a client must take care of. Written from the
code; the decisions behind it are [ADR 0014](../../adr/0014-browser-sign-in-through-bff-endpoints.md) (browser sign-in
through the BFF), [ADR 0016](../../adr/0016-authentication-behind-the-gateway.md) (authentication behind the gateway),
[ADR 0026](../../adr/0026-employee-derived-authorization.md) and [ADR 0028](../../adr/0028-permissions-model.md) (rights).

**In short:** a client signs in through the BFF and then holds an HttpOnly session cookie. Every unsafe request also
sends an antiforgery header. There are **no API keys and no bearer tokens for clients**: the only token in the system,
the internal token, never leaves the server side. Every endpoint requires a permission, and the database checks the same
permission again.

The [specification files](../schemas/) state this per operation with two security schemes: `session` (the cookie) on
every operation that needs a signed-in user, and `antiforgery` (the header) on every POST, PUT, PATCH and DELETE.

## Signing in

```mermaid
sequenceDiagram
  autonumber
  participant C as Client (browser or curl)
  participant B as BFF (gateway, or the local SmartSpare.Host)
  participant I as Identity
  C->>B: GET /bff/antiforgery
  B-->>C: 200 {requestToken, headerName} + cookie __Host-SmartSpare-AF
  C->>B: POST /bff/login {userName, password, rememberMe}<br/>X-XSRF-TOKEN: requestToken
  B->>B: antiforgery check (400 SS-AUTH-002), rate limit (429 SS-AUTH-005)
  B->>I: verify the credentials (in process, or HTTP to the Identity service)
  I-->>B: user, roles, brands, hubs and security stamp, or a refusal
  B-->>C: 204 + cookie __Host-SmartSpare (or 400 SS-AUTH-001)
  C->>B: GET /bff/antiforgery (the token is bound to the user now)
  B-->>C: 200 {requestToken}
  C->>B: any /api/v1 call with the cookie (+ X-XSRF-TOKEN on writes)
```

1. **Antiforgery token.** `GET /bff/antiforgery` answers the request token and its header name, `X-XSRF-TOKEN`, and sets
   the antiforgery cookie `__Host-SmartSpare-AF`.
2. **Sign-in.** `POST /bff/login` with `{ "userName", "password", "rememberMe" }` and the header. Identity checks the
   password. Every failure answers the same 400 `SS-AUTH-001`: wrong password, unknown user, deactivated, anonymised or
   locked account. An unknown user name still computes a password hash, so the answer takes as long as for a real one.
3. **The session cookie** `__Host-SmartSpare`: HttpOnly (scripts cannot read it), Secure, SameSite=Strict, path `/`. It
   lasts 8 hours with sliding expiration. With `rememberMe` it is persistent; otherwise it ends with the browser session.
4. **A new antiforgery token** after sign-in: the token is bound to the user, so the anonymous one no longer validates.
5. `GET /bff/me` tells whether the session is signed in and lists the user's roles, brands, hubs and permissions.
   `POST /bff/logout` ends the session.

[Getting started](../guides/getting-started.md) does this with `curl`.

## Every request after sign-in

- **The cookie** goes with every request. `/api` and `/bff` answer 401 (`SS-AUTH-003`) without a valid session and 403
  (`SS-AUTH-004`) without the permission; they never redirect to a sign-in page.
- **The antiforgery header** `X-XSRF-TOKEN` goes with every POST, PUT, PATCH and DELETE, sign-in and sign-out included.
  Without it, or with a stale one: 400 `SS-AUTH-002`. The check runs in the local `SmartSpare.Host` on every module endpoint and in
  the gateway in front of its proxy.
- **The session is checked again every 30 seconds** against Identity. A rotated security stamp (password change,
  deactivation, anonymisation) ends the session at the next check (401). Changed roles, positions or assignments replace
  the session's rights at the next check, without a new sign-in.

## Behind the gateway: the internal token

```mermaid
sequenceDiagram
  participant C as Client
  participant G as Gateway (BFF)
  participant S as Module service
  C->>G: /api/v1/inventory/... + cookie + X-XSRF-TOKEN
  G->>G: cookie valid? antiforgery valid?
  G->>G: internal token for this session (cached, renewed 30 s before expiry)
  G->>S: same request, Authorization: Bearer <internal token><br/>(Cookie, X-XSRF-TOKEN removed)
  S->>S: validate ES256 signature, issuer, audience, lifetime
  S-->>G: response
  G-->>C: response
```

- The gateway mints a **2-minute ES256 token** per session (issuer `smartspare-gateway`, audience `smartspare-internal`,
  30 seconds of clock skew). It carries the user id, name, roles, brands, hubs, the session id and the permissions as a
  compact bit set. It never carries the security stamp.
- Only the gateway holds the private key; services hold the public key and accept nothing else. Services have internal
  ingress only, so a client cannot reach them directly.
- Before forwarding, the gateway removes the `Cookie`, `Authorization` and `X-XSRF-TOKEN` headers.
- The local `SmartSpare.Host` (development and tests) takes the principal straight from the cookie, and also accepts an internal
  token (`Authorization: Bearer`), which the tests use. A module cannot tell which topology it runs in.

## Permissions

- Every endpoint requires a **permission** of the catalogue (`<Module>.<Resource>.<Action>`, ADR 0028), never a role.
  The reference pages name it per operation. Roles are data: bundles of permissions that positions grant to employees
  (ADR 0026). The session holds the roles, and the API expands them into permissions.
- The seeded default roles hold every `View` permission, so every role reads, but a user without one does not.
- **Brand scope** applies to five decisions: approving and cancelling a transfer, approving and cancelling a purchase
  order, and deciding a recommendation. The user needs the action's permission, plus either its `...AnyBrand` permission
  or every affected brand among the session's brands; otherwise 403. Reads are never brand-scoped.
- **Hub scope** applies to writes at a hub (stock adjustments, counter sales, dispatch and receipt of transfers, goods
  receipts). The user needs `Organisation.Scope.AllHubs` or the hub among the session's hubs; otherwise 403 `SS302`.
- **The database checks again.** An endpoint that writes through a SQL function requires the permission the function
  checks (`PolicySqlPermissionParityTests`). Every catalogue write is checked by a trigger with the same permission (#232).
  A write that bypassed the API without the permission is refused with `SS301`.

## Passwords and accounts

- Passwords are hashed with PBKDF2-HMAC-SHA512 at 220,000 iterations; older hashes are re-hashed at the next sign-in.
- A new password has at least 12 characters, at least 4 of them different; there are no character-class rules.
  `POST /api/v1/identity/me/password` changes the own password.
- Five failed sign-ins lock the account for 15 minutes. The answer stays 400 `SS-AUTH-001`, so it does not reveal the
  lock.

## Security notes for clients

- **Never store the password.** Keep the session in the client's cookie jar; there is no token to store.
- **Keep the cookie jar private.** Whoever holds the `__Host-SmartSpare` cookie holds the session until it expires or is
  signed out. Sign out when done (`POST /bff/logout`).
- **HTTPS only.** The cookies are `__Host-` and Secure: they are never sent over plain HTTP.
- **Fetch the antiforgery token after sign-in**, and fetch a new one if a write answers 400 `SS-AUTH-002`.
- **Handle 401 by signing in again.** A session ends at its 8-hour limit, at sign-out, or at the next 30-second check
  after an administrator changed the account.
- **Do not rely on the permission list to decide what is allowed.** `GET /bff/me` lists the permissions so a client can
  hide what the user may not do, but the server decides every request.
- **The documentation is public; the data is not.** The OpenAPI documents and Scalar need no sign-in
  ([ADR 0019](../../adr/0019-public-api-documentation.md)); every operation they describe does.

## Known limitations

- There is no machine-to-machine credential (API key or client credentials): an integration signs in as a user. Adding
  one would need a new ADR.
