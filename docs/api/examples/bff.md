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
  "requestToken": "CfDJ8BGmjn7gwDxLvHn-tm10Z9OAsHUuDnfHc4SJ0_8vx0kAD55S_2aHau43M_XFWx6xdmg7rl3Qv4OO0A_DMO9B74JqEGp9PVs17m6-kwUAVr7HBasV-UdR4Srs6ydMHHSJZ6ybWHF84AzU5DiOxsjA53g",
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
  "traceId": "baff06125a00c015dcb3447a9382db8e"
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
  "traceId": "3ff0c07492c01b1347b8a383c84b4867",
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
  "traceId": "5ec4e42e9cd8e8e9e24f6e676e9c3f39"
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
  "traceId": "bb5a19e5e59c5ab175045a9de4763d4b",
  "code": "SS-AUTH-003"
}
```
