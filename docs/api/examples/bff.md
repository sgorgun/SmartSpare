# Examples: bff

Real exchanges of the `bff` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/bff.md).

## `GET /bff/antiforgery`

**Typical: 200**

Request: `GET /bff/antiforgery`

Response: `200`

```json
{
  "requestToken": "CfDJ8L8busbfDX9Hs9hBAVxHOtJpRgvthU2uCj-7G5oVHwpbOzuCDjbuK9uJWlNqd3q9uRSOoOr59ZwtYpMciYnviz5VCgBK-BN8Wc6-a7np2Y38D-taCBP9foQ_WQuIXRPiLK-BytRrNFbQW-AuT5SNd6k",
  "headerName": "X-XSRF-TOKEN"
}
```

## `GET /bff/me`

**Typical: 200**

Request: `GET /bff/me`

Response: `200`

```json
{
  "isAuthenticated": false,
  "userId": null,
  "userName": null,
  "roles": [],
  "brandIds": [],
  "homeWarehouseIds": [],
  "permissions": []
}
```

## `GET /bff/version`

**Typical: 200**

Request: `GET /bff/version`

Response: `200`

```json
{
  "version": "development",
  "commit": null
}
```

## `POST /bff/login`

**Typical: 204**

Request: `POST /bff/login`

```json
{
  "userName": "it.both",
  "password": "<password>",
  "rememberMe": false
}
```

Response: `204`, no body

**Error: 400**

Request: `POST /bff/login`

```json
{
  "userName": "",
  "password": "<password>",
  "rememberMe": false
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Sign-in failed",
  "status": 400,
  "detail": "The user name or password is incorrect.",
  "code": "SS-AUTH-001",
  "traceId": "60ccbaf0b759650db7704ad51f608052"
}
```

**Error: 429**

Request: `POST /bff/login`

```json
{
  "userName": "someone",
  "password": "<password>",
  "rememberMe": false
}
```

Response: `429` with `Retry-After: 60`

```json
{
  "title": "Too Many Requests",
  "status": 429,
  "traceId": "9e2d8cb0bd10c96ba99cc7bf7a9ac447",
  "code": "SS-AUTH-005"
}
```

## `POST /bff/logout`

**Typical: 204**

Request: `POST /bff/logout`

Response: `204`, no body

**Error: 400**

Request: `POST /bff/logout`

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Antiforgery validation failed",
  "status": 400,
  "detail": "The request is missing a valid antiforgery token. Reload the page and try again.",
  "code": "SS-AUTH-002",
  "traceId": "407aab02bb12b608f670b33802bcadef"
}
```

**Error: 401**

Request: `POST /bff/logout`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "8b6f03fbf208e721eb4dbb44a3166f50",
  "code": "SS-AUTH-003"
}
```
