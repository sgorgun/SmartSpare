# Getting started

Run SmartSpare locally, get a session and make your first API calls with `curl`. About ten minutes. The next step is the
[integration tutorial](integration-tutorial.md), which follows one realistic workflow end to end.

The responses below are real: they were recorded from the API by the test that runs the tutorial
(`IntegrationTutorialTests`, on the demo data) and copied in by `tools/api_examples.py fill`. Ids, times and tokens are
those of that run; arrays longer than three elements show their first three.

## 1. Run the API

You need the .NET 10 SDK and Docker. From the repository root:

```bash
dotnet run --project src/SmartSpare.AppHost
```

This is the fast development start: one local process with the same API. To run the gateway and the six services instead, add
`-- --topology services` and use `https://localhost:7090` below.

The Aspire dashboard opens. Then, once:

1. On the `postgres` resource, open the menu "..." and run **Load demo data**.
2. Under **Parameters**, look up `demo-user-password`: every demo user signs in with it
   ([README, "Sign in as a demo user"](../../../README.md#sign-in-as-a-demo-user)). To choose your own, run
   `dotnet user-secrets set Parameters:demo-user-password <value> --project src/SmartSpare.AppHost` before loading the
   demo data.

`SmartSpare.Host` answers at `https://localhost:7080` (the `host` link in the dashboard). Its documentation is public:
`https://localhost:7080/scalar` and `https://localhost:7080/openapi/inventory.json`.

## 2. Get a session

SmartSpare has no API keys and no bearer tokens for clients: a client holds a session cookie, like the web app
([authentication](../concepts/authentication.md)). `curl` keeps the cookies in a file. The examples use `jq` to read
JSON; `-k` accepts the local development certificate.

```bash
export API=https://localhost:7080
export JAR=cookies.txt
export SMARTSPARE_PASSWORD='<demo-user-password>'   # from the dashboard; never commit it
```

**Antiforgery token.** Every POST, PUT, PATCH and DELETE needs one, sign-in included. The call also sets the antiforgery
cookie in the jar:

```bash
TOKEN=$(curl -sk -c $JAR -b $JAR $API/bff/antiforgery | jq -r .requestToken)
```

<!-- recorded: antiforgery -->
```http
HTTP 200

{
  "requestToken": "CfDJ8ModtVWP1pZLgckPWoo5mVjzaur91V6SUC7KyjiNIx_O0gz_ca5mEYQZY_slKIK0f_y4FXq6bj8NxMyZLzW8F2OIrG69MSEdSV1QKXld-35Z8_qz3yliNtpmlM7LwmAM2ubfE4LHuylbSv_cjC5ELUE",
  "headerName": "X-XSRF-TOKEN"
}
```

**Sign in** as `tomas.radzevicius`, a brand manager who may do everything in this guide:

```bash
curl -sk -c $JAR -b $JAR -X POST $API/bff/login \
  -H "X-XSRF-TOKEN: $TOKEN" -H "Content-Type: application/json" \
  -d "{\"userName\":\"tomas.radzevicius\",\"password\":\"$SMARTSPARE_PASSWORD\",\"rememberMe\":false}" \
  -o /dev/null -w "%{http_code}\n"
```

<!-- recorded: login -->
```http
HTTP 204
```

The answer is `204` with the HttpOnly cookie `__Host-SmartSpare` in the jar. A wrong user name or password gives `400`
with the code `SS-AUTH-001`, the same for every cause; repeated failures give `429` with `Retry-After`
([errors](../concepts/errors.md)).

**Who am I:**

```bash
curl -sk -b $JAR $API/bff/me
```

<!-- recorded: me -->
```http
HTTP 200

{
  "isAuthenticated": true,
  "userId": "00000000-0000-4000-8000-000000000001",
  "userName": "tomas.radzevicius",
  "roles": [
    "BRAND_MANAGER"
  ],
  "brandIds": [
    1,
    5
  ],
  "homeWarehouseIds": [],
  "permissions": [
    "Fleet.Customer.View",
    "Fleet.Machine.View",
    "Fleet.MachineModel.View"
  ]
}
```

**A new antiforgery token.** The first one was bound to the anonymous session, so fetch it again after sign-in:

```bash
TOKEN=$(curl -sk -c $JAR -b $JAR $API/bff/antiforgery | jq -r .requestToken)
```

## 3. Your first call

Search the parts catalogue:

```bash
curl -sk -b $JAR "$API/api/v1/inventory/parts?search=CP-4821&pageSize=5"
```

<!-- recorded: find-part -->
```http
HTTP 200

{
  "items": [
    {
      "id": 201,
      "brandCode": "CLAAS",
      "oemPartNumber": "CP-4821",
      "description": "Heavy-duty straw chopper blade",
      "categoryName": "Straw chopper blades",
      "unitOfMeasure": "PCS",
      "unitCost": 38.5,
      "brandId": 1,
      "categoryId": 21,
      "categoryCode": "CHOPPER_BLADES",
      "uomId": 1,
      "weightKg": 0.85,
      "isConditionBased": false,
      "manufacturerId": null,
      "manufacturerCode": null,
      "isArchived": false,
      "version": "988"
    }
  ],
  "page": 1,
  "pageSize": 5,
  "totalCount": 1
}
```

Lists are paged: `page` from 1, `pageSize` 25 by default and at most 100, and `totalCount` counts every match
([pagination](../concepts/pagination.md)).

## 4. When something is wrong

Every error is a ProblemDetails body with a stable `code` and the `traceId` that support uses to find the request
([errors](../concepts/errors.md)). Without the cookie, any `/api/v1` call answers `401`:

```bash
curl -sk "$API/api/v1/inventory/parts?search=CP-4821"
```

<!-- recorded: anonymous-call -->
```http
HTTP 401

{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "5310066d3019e1adcd6e10522a85d308",
  "code": "SS-AUTH-003"
}
```

A write without the `X-XSRF-TOKEN` header answers `400` with the code `SS-AUTH-002`; a signed-in user without the
operation's permission gets `403`.

## 5. Sign out

```bash
curl -sk -c $JAR -b $JAR -X POST $API/bff/logout -H "X-XSRF-TOKEN: $TOKEN" -o /dev/null -w "%{http_code}\n"
```

The answer is `204`, and the cookie no longer opens a session.

## Next

- [Integration tutorial](integration-tutorial.md): find a part, check its stock, read a recommendation, and create and
  submit a purchase order.
- [Reference](../README.md#reference-pages): every operation with its permission and responses.
- [Examples](../examples/README.md): a recorded request and response for every operation, typical and error cases.
