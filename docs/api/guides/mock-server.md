# Mock server

Develop a client before you can run SmartSpare, or test it without data: a mock server answers every documented
operation of one document with its examples, straight from the committed [specification files](../schemas/). It runs
[Prism](https://github.com/stoplightio/prism) (version pinned in `tools/api-mock.sh`); nothing of SmartSpare runs.

## Start it

You need Node.js 24.18 or later. From the repository root:

```bash
tools/api-mock.sh inventory          # http://127.0.0.1:4010/api/v1/inventory/...
tools/api-mock.sh procurement 4011   # another document on another port
```

The documents are `bff`, `identity`, `inventory`, `fleet`, `procurement`, `forecasting` and `reporting`.

## Call it

Prism checks each request against the document, including its security requirement, so send a session cookie (any
value) and, on writes, the antiforgery header:

```bash
curl -s http://127.0.0.1:4010/api/v1/inventory/warehouses/lookup -H "Cookie: __Host-SmartSpare=mock"
```

- **Which example:** ask for a recorded one by name with `-H "Prefer: example=recorded-200"` (CI checks exactly this,
  below); without a preference Prism picks an example of the operation's success status itself. Prism's `Prefer`
  header can also ask for another status (`code=404`); see Prism's documentation
  ([how the examples are named](../examples/README.md)).
- **Invalid requests** (a missing cookie, a missing required parameter, a body that breaks the schema) get an error from
  Prism that lists the violations, not SmartSpare's ProblemDetails.

## What it is not

The mock knows the contract, not the rules behind it: it does not store anything, does not check stock, permissions,
versions or status transitions, and always answers the same example. Use the
[sandbox](sandbox.md) or the local `SmartSpare.Host` for behaviour.

## How it is kept working

CI's "Docs and repository checks" runs `tools/check.sh api-mock` ([`tools/api_mock_check.py`](../../../tools/api_mock_check.py)):
it starts the mock of every document and asks it for up to three recorded examples each, which must come back exactly.
