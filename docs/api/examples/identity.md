# Examples: identity

Real exchanges of the `identity` document, recorded while the tests ran and picked by `tools/api_examples.py`
([how](README.md)). Ids, times and trace ids are those of the test run. Arrays longer than three elements show
their first three. The operations and their permissions are in the [reference](../reference/identity.md).

## `GET /api/v1/identity/employees`

**Typical: 200**

Request: `GET /api/v1/identity/employees`

Response: `200`

```json
{
  "items": [
    {
      "id": "00000000-0000-4000-8000-000000000107",
      "code": "E0107",
      "fullName": "Arūnas Butkus",
      "email": null,
      "phone": "+370 612 10107",
      "positionId": 10,
      "positionCode": "WORKSHOP_FOREMAN",
      "positionName": "Workshop foreman",
      "hiredOn": "2011-03-21",
      "leftOn": null,
      "isArchived": false,
      "isAnonymised": false,
      "accountUserName": null,
      "version": "988"
    },
    {
      "id": "00000000-0000-4000-8000-000000000003",
      "code": "E0003",
      "fullName": "Darius Petraitis",
      "email": "darius.petraitis@dealer.example",
      "phone": "+370 612 10003",
      "positionId": 2,
      "positionCode": "COMMERCIAL_DIRECTOR",
      "positionName": "Commercial director",
      "hiredOn": "2016-09-01",
      "leftOn": null,
      "isArchived": false,
      "isAnonymised": false,
      "accountUserName": "darius.petraitis",
      "version": "988"
    },
    {
      "id": "00000000-0000-4000-8000-000000000006",
      "code": "E0006",
      "fullName": "Eglė Stankevičiūtė",
      "email": "egle.stankeviciute@dealer.example",
      "phone": "+370 612 10006",
      "positionId": 4,
      "positionCode": "WAREHOUSE_KEEPER",
      "positionName": "Warehouse keeper",
      "hiredOn": "2022-01-10",
      "leftOn": null,
      "isArchived": false,
      "isAnonymised": false,
      "accountUserName": "egle.stankeviciute",
      "version": "988"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 20
}
```

**Error: 403**

Request: `GET /api/v1/identity/employees`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "0e14c3e40d733a017fcc34698e98b5b8",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/identity/employees`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "365613ec82d89269a4d02c70aaf439f2",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/employees/{id}`

**Typical: 200**

Request: `GET /api/v1/identity/employees/30182cb7-7260-4bf1-8ef5-f72875436a53`

Response: `200` with `ETag: "2011"`

```json
{
  "id": "30182cb7-7260-4bf1-8ef5-f72875436a53",
  "code": "E131883",
  "fullName": "Test User",
  "email": null,
  "phone": null,
  "positionId": 42,
  "positionCode": "T_30182CB77260",
  "positionName": "Test position",
  "hiredOn": null,
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": "rdnace.admin",
  "version": "2011"
}
```

**Error: 401**

Request: `GET /api/v1/identity/employees/00000000-0000-4000-8000-000000000001`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "f1737326c3cf0068dab98eb7edb148b1",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/permissions`

**Typical: 200**

Request: `GET /api/v1/identity/permissions`

Response: `200`

```json
[
  {
    "name": "Organisation.Employee.View",
    "module": "Organisation",
    "description": "See employees and their positions."
  },
  {
    "name": "Organisation.Employee.Create",
    "module": "Organisation",
    "description": "Add employees."
  },
  {
    "name": "Organisation.Employee.Edit",
    "module": "Organisation",
    "description": "Change an employee's data and position."
  }
]
```

**Error: 401**

Request: `GET /api/v1/identity/permissions`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "80b6afea8b6602a0fc0cdca31b6218f3",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/positions`

**Typical: 200**

Request: `GET /api/v1/identity/positions?search=WAREHOUSE_KEEPER`

Response: `200`

```json
{
  "items": [
    {
      "id": 4,
      "code": "WAREHOUSE_KEEPER",
      "name": "Warehouse keeper",
      "description": "Receives, stores and issues parts at a hub.",
      "roles": [
        "WAREHOUSE_KEEPER"
      ],
      "isLocked": false,
      "isArchived": false,
      "activeEmployees": 0,
      "version": "814"
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 403**

Request: `GET /api/v1/identity/positions`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "0e662e602138f19b9e44d3bc464161da",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/identity/positions`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3398952b79c5a05b5b5d14d55a5531ee",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/positions/{id}`

**Typical: 200**

Request: `GET /api/v1/identity/positions/42`

Response: `200` with `ETag: "2011"`

```json
{
  "id": 42,
  "code": "T_30182CB77260",
  "name": "Test position",
  "description": null,
  "roles": [
    "ADMINISTRATOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 1,
  "version": "2011"
}
```

**Error: 401**

Request: `GET /api/v1/identity/positions/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "37fc811084d64b273893384fbfbc2978",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/roles`

**Typical: 200**

Request: `GET /api/v1/identity/roles`

Response: `200`

```json
[
  {
    "id": 6,
    "code": "ADMINISTRATOR",
    "name": "System administrator",
    "description": "Manages users, roles and reference data.",
    "permissions": [
      "Audit.Log.View",
      "Fleet.Customer.Anonymise",
      "Fleet.Customer.Archive"
    ],
    "isLocked": true,
    "isArchived": false,
    "positions": [
      "SYSTEM_ADMINISTRATOR"
    ],
    "hasDefault": true,
    "isDefault": true,
    "upgradePending": null,
    "version": "928"
  },
  {
    "id": 1,
    "code": "BRAND_MANAGER",
    "name": "Category brand manager",
    "description": "Owns parts availability of assigned brands; approves transfers and POs.",
    "permissions": [
      "Fleet.Customer.View",
      "Fleet.Machine.View",
      "Fleet.MachineModel.View"
    ],
    "isLocked": false,
    "isArchived": false,
    "positions": [
      "BRAND_MANAGER",
      "COMMERCIAL_DIRECTOR"
    ],
    "hasDefault": true,
    "isDefault": true,
    "upgradePending": null,
    "version": "804"
  },
  {
    "id": 4,
    "code": "INVENTORY_PLANNER",
    "name": "Central inventory planner",
    "description": "Runs forecasts, configures supplier rules, flags exceptional demand.",
    "permissions": [
      "Fleet.Customer.View",
      "Fleet.Machine.View",
      "Fleet.MachineModel.View"
    ],
    "isLocked": false,
    "isArchived": false,
    "positions": [
      "INVENTORY_PLANNER"
    ],
    "hasDefault": true,
    "isDefault": true,
    "upgradePending": null,
    "version": "804"
  }
]
```

**Error: 401**

Request: `GET /api/v1/identity/roles`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "94e0977e802dfd1995cf4a88f1dfc1e6",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/roles/{id}`

**Typical: 200**

Request: `GET /api/v1/identity/roles/1`

Response: `200` with `ETag: "804"`

```json
{
  "id": 1,
  "code": "BRAND_MANAGER",
  "name": "Category brand manager",
  "description": "Owns parts availability of assigned brands; approves transfers and POs.",
  "permissions": [
    "Fleet.Customer.View",
    "Fleet.Machine.View",
    "Fleet.MachineModel.View"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [
    "BRAND_MANAGER",
    "COMMERCIAL_DIRECTOR"
  ],
  "hasDefault": true,
  "isDefault": true,
  "upgradePending": null,
  "version": "804"
}
```

**Error: 401**

Request: `GET /api/v1/identity/roles/1`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "8571454363ce3164f371558948783a0b",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/users`

**Typical: 200**

Request: `GET /api/v1/identity/users?search=ua8d701c.self`

Response: `200`

```json
{
  "items": [
    {
      "id": "783e0bf7-e7a0-4f78-9294-d4e8b94db60c",
      "userName": "ua8d701c.self",
      "fullNameMasked": "T. P.",
      "emailMasked": null,
      "isActive": true,
      "isLockedOut": false,
      "isAnonymised": false,
      "homeWarehouseId": null,
      "roles": [
        "ADMINISTRATOR"
      ],
      "brands": [],
      "lastLoginAt": null,
      "employeeId": "887b1141-05e0-4172-9bb9-bec168a70f87",
      "employeeCode": "E299179",
      "positionName": "Position self",
      "rights": [
        {
          "kind": "Role",
          "value": "ADMINISTRATOR",
          "origin": "Position",
          "originName": "Position self"
        }
      ],
      "withoutEffect": [],
      "inactiveReason": null
    }
  ],
  "page": 1,
  "pageSize": 25,
  "totalCount": 1
}
```

**Error: 403**

Request: `GET /api/v1/identity/users`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Forbidden",
  "status": 403,
  "traceId": "4d0b9d1b7589332dc00739dc63159ded",
  "code": "SS-AUTH-004"
}
```

**Error: 401**

Request: `GET /api/v1/identity/users`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "6dddb9607edc49256be305b3c5ff8c0c",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/users/form-options`

**Typical: 200**

Request: `GET /api/v1/identity/users/form-options`

Response: `200`

```json
{
  "roles": [
    "ADMINISTRATOR",
    "BRAND_MANAGER",
    "INVENTORY_PLANNER"
  ],
  "brands": [
    "CASE",
    "CLAAS",
    "FENDT"
  ],
  "hubs": [
    {
      "id": 3,
      "code": "KLP",
      "name": "Klaipėda Regional Depot"
    },
    {
      "id": 2,
      "code": "KNS",
      "name": "Kaunas Regional Depot"
    },
    {
      "id": 6,
      "code": "MRJ",
      "name": "Marijampolė Regional Depot"
    }
  ]
}
```

**Error: 401**

Request: `GET /api/v1/identity/users/form-options`

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "838129c3e942b530f9a7ca9d92b41d42",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/employees`

**Typical: 201**

Request: `POST /api/v1/identity/employees`

```json
{
  "code": "E0901",
  "fullName": "Leaving Keeper",
  "email": null,
  "phone": null,
  "positionId": 4,
  "hiredOn": "2026-01-01"
}
```

Response: `201` with `Location: /api/v1/identity/employees/320cf3a5-b97e-49b7-8e34-366f1a825aff`

```json
{
  "id": "320cf3a5-b97e-49b7-8e34-366f1a825aff",
  "code": "E0901",
  "fullName": "Leaving Keeper",
  "email": null,
  "phone": null,
  "positionId": 4,
  "positionCode": "WAREHOUSE_KEEPER",
  "positionName": "Warehouse keeper",
  "hiredOn": "2026-01-01",
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": null,
  "version": "2508"
}
```

**Error: 401**

Request: `POST /api/v1/identity/employees`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "3f8e7ff4f564a1695f33470910c9c6be",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/employees/{id}/account`

**Typical: 201**

Request: `POST /api/v1/identity/employees/320cf3a5-b97e-49b7-8e34-366f1a825aff/account`

```json
{
  "userName": "leaving.keeper",
  "password": "<password>"
}
```

Response: `201` with `Location: /api/v1/identity/employees/320cf3a5-b97e-49b7-8e34-366f1a825aff`

```json
{
  "id": "320cf3a5-b97e-49b7-8e34-366f1a825aff",
  "code": "E0901",
  "fullName": "Leaving Keeper",
  "email": null,
  "phone": null,
  "positionId": 4,
  "positionCode": "WAREHOUSE_KEEPER",
  "positionName": "Warehouse keeper",
  "hiredOn": "2026-01-01",
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": "leaving.keeper",
  "version": "2508"
}
```

**Error: 409**

Request: `POST /api/v1/identity/employees/03810ca6-ee89-4139-a042-758f97571ef4/account`

```json
{
  "userName": "ua228da9.other",
  "password": "<password>"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The employee already has a user account.",
  "code": "Identity.AccountExists",
  "traceId": "e3afac6c1cb503c44f4cbb60f38eb830"
}
```

**Error: 400**

Request: `POST /api/v1/identity/employees/35e81efc-2c22-4e2c-a247-5702bd1265c9/account`

```json
{
  "userName": "ua228da9.weak",
  "password": "<password>"
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "One or more validation errors occurred.",
  "errors": {
    "Request.Password.Password": [
      "A password has at least 12 characters."
    ]
  },
  "code": "Validation",
  "traceId": "10c458ec3fcd76bcc7fd0b04a9e30bb3"
}
```

## `POST /api/v1/identity/employees/{id}/anonymise`

**Typical: 200**

Request: `POST /api/v1/identity/employees/ce198395-206e-4851-b2e2-925c7e4d2ca0/anonymise`

Response: `200`

```json
{
  "id": "ce198395-206e-4851-b2e2-925c7e4d2ca0",
  "code": "E903534",
  "fullName": "Anonymised Employee",
  "email": null,
  "phone": null,
  "positionId": 4,
  "positionCode": "WAREHOUSE_KEEPER",
  "positionName": "Warehouse keeper",
  "hiredOn": "2026-01-01",
  "leftOn": "2026-12-10",
  "isArchived": true,
  "isAnonymised": true,
  "accountUserName": "anon_2d7254244f80",
  "version": "1156"
}
```

**Error: 401**

Request: `POST /api/v1/identity/employees/00000000-0000-4000-8000-000000000001/anonymise`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "b694229d0eed5baebeae7b2a9f5d3d93",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/employees/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/identity/employees/320cf3a5-b97e-49b7-8e34-366f1a825aff/archive` with `If-Match: "2508"`

```json
{
  "leftOn": "2026-12-31"
}
```

Response: `200`

```json
{
  "id": "320cf3a5-b97e-49b7-8e34-366f1a825aff",
  "code": "E0901",
  "fullName": "Leaving Keeper",
  "email": null,
  "phone": null,
  "positionId": 4,
  "positionCode": "WAREHOUSE_KEEPER",
  "positionName": "Warehouse keeper",
  "hiredOn": "2026-01-01",
  "leftOn": "2026-12-31",
  "isArchived": true,
  "isAnonymised": false,
  "accountUserName": "leaving.keeper",
  "version": "2516"
}
```

**Error: 422**

Request: `POST /api/v1/identity/employees/887b1141-05e0-4172-9bb9-bec168a70f87/archive` with `If-Match: "1296"`

```json
{
  "leftOn": "2026-12-31"
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "You cannot deactivate yourself or remove your own Administrator role.",
  "code": "Identity.OwnAdministration",
  "traceId": "5a989a1a3336e25dc153691413574697"
}
```

**Error: 409**

Request: `POST /api/v1/identity/employees/00000000-0000-4000-8000-000000000011/archive` with `If-Match: "988"`

```json
{
  "leftOn": "2026-12-31"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "This change would leave SmartSpare without an active administrator.",
  "code": "Identity.LastAdministrator",
  "traceId": "101b74b6aab42b884dea5d6da94d945a"
}
```

## `POST /api/v1/identity/employees/{id}/restore`

**Error: 401**

Request: `POST /api/v1/identity/employees/00000000-0000-4000-8000-000000000001/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "f9daafb14ea7e2817a5afd46298ef4ad",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/me/password`

**Typical: 204**

Request: `POST /api/v1/identity/me/password`

```json
{
  "currentPassword": "<password>",
  "newPassword": "<password>"
}
```

Response: `204`, no body

**Error: 400**

Request: `POST /api/v1/identity/me/password`

```json
{
  "currentPassword": "<password>",
  "newPassword": "<password>"
}
```

Response: `400`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.1",
  "title": "Validation failed",
  "status": 400,
  "detail": "The current password is not correct.",
  "code": "Identity.WrongPassword",
  "traceId": "0c9cdf74e137594e5e8af2ebdae0ec74"
}
```

**Error: 401**

Request: `POST /api/v1/identity/me/password`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "fc2236435e4cf835b8d33f28039ecc5f",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/positions`

**Typical: 201**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "UA228DA9_TAKEN",
  "name": "Position taken",
  "description": null,
  "roles": [
    "SPONSOR"
  ]
}
```

Response: `201` with `Location: /api/v1/identity/positions/21`

```json
{
  "id": 21,
  "code": "UA228DA9_TAKEN",
  "name": "Position taken",
  "description": null,
  "roles": [
    "SPONSOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 0,
  "version": "1317"
}
```

**Error: 422**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "RDMNZG_OLD",
  "name": "Old",
  "description": null,
  "roles": [
    "RDMNZG_UNUSED"
  ]
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The role is archived and cannot be put in a role template.",
  "code": "SS500",
  "traceId": "a9ccd50539a6dd4b3d0d7eb5ca043d5c"
}
```

**Error: 409**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "RPJBUE_BUYER",
  "name": "Buyer",
  "description": null,
  "roles": [
    "BRAND_MANAGER",
    "RPJBUE_SUPPLIER"
  ]
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Separation of duties: Procurement.PurchaseOrder.Create and Procurement.Supplier.Edit cannot be held together (ADR 0028).",
  "code": "Identity.DutyConflict",
  "traceId": "62fcb51fb89a2ba0a02019b99b2b834d"
}
```

## `POST /api/v1/identity/positions/{id}/archive`

**Error: 422**

Request: `POST /api/v1/identity/positions/8/archive` with `If-Match: "929"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "This built-in position is locked: it cannot be changed or archived.",
  "code": "Identity.PositionLocked",
  "traceId": "a8ae036e462a11073d64d282a4b66d12"
}
```

**Error: 409**

Request: `POST /api/v1/identity/positions/12/archive` with `If-Match: "1188"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The position cannot be archived while active employees hold it.",
  "code": "SS501",
  "traceId": "8a1edde9b753cce899f658072d272733"
}
```

## `POST /api/v1/identity/positions/{id}/restore`

**Error: 401**

Request: `POST /api/v1/identity/positions/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c216826422d80730bc38029d9cc4e330",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles`

**Typical: 201**

Request: `POST /api/v1/identity/roles`

```json
{
  "code": "RDMNZG_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": []
}
```

Response: `201` with `Location: /api/v1/identity/roles/15`

```json
{
  "id": 15,
  "code": "RDMNZG_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": [],
  "isLocked": false,
  "isArchived": false,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2252"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles`

```json
{
  "code": "RONSCV_CLERK",
  "name": "Again",
  "description": null,
  "permissions": []
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "This code is already used.",
  "code": "Identity.CodeTaken",
  "traceId": "ff69d55c81c5295583c42ae96966c940"
}
```

**Error: 401**

Request: `POST /api/v1/identity/roles`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "56f1d0769730a221f29f4db3b7899c6c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/identity/roles/15/archive` with `If-Match: "2252"`

Response: `200`

```json
{
  "id": 15,
  "code": "RDMNZG_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": [],
  "isLocked": false,
  "isArchived": true,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2254"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles/14/archive` with `If-Match: "2249"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The role cannot be archived while a position's role template holds it.",
  "code": "SS501",
  "traceId": "3b6c3414ebb166f1f629a53e0b774e68"
}
```

**Error: 401**

Request: `POST /api/v1/identity/roles/1/archive`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "1f13da0abd2633457d4aafaabe5ebc71",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/confirm-upgrade`

**Typical: 200**

Request: `POST /api/v1/identity/roles/5/confirm-upgrade` with `If-Match: "2213"`

Response: `200`

```json
{
  "id": 5,
  "code": "SPONSOR",
  "name": "Project sponsor / manager",
  "description": "Approves large purchase orders, reads the audit trail.",
  "permissions": [
    "Audit.Log.View",
    "Fleet.Customer.View",
    "Fleet.Machine.View"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [
    "COMMERCIAL_DIRECTOR",
    "MANAGING_DIRECTOR",
    "T_7AC6E3D30C35"
  ],
  "hasDefault": true,
  "isDefault": true,
  "upgradePending": null,
  "version": "2215"
}
```

**Error: 422**

Request: `POST /api/v1/identity/roles/5/confirm-upgrade` with `If-Match: "2215"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "No upgrade change of this role is waiting for confirmation.",
  "code": "Identity.NoUpgradePending",
  "traceId": "2ddec1551f08b23ca978b0a719af3eb7"
}
```

**Error: 401**

Request: `POST /api/v1/identity/roles/1/confirm-upgrade`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "4aa2636b7a44eb84c18c40947bf690ee",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/copy`

**Typical: 201**

Request: `POST /api/v1/identity/roles/6/copy`

```json
{
  "code": "RZDNRE_ADMIN",
  "name": "Deputy administrator"
}
```

Response: `201` with `Location: /api/v1/identity/roles/17`

```json
{
  "id": 17,
  "code": "RZDNRE_ADMIN",
  "name": "Deputy administrator",
  "description": "Manages users, roles and reference data.",
  "permissions": [
    "Audit.Log.View",
    "Fleet.Customer.Anonymise",
    "Fleet.Customer.Archive"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2322"
}
```

**Error: 422**

Request: `POST /api/v1/identity/roles/7/copy`

```json
{
  "code": "RZDNRE_ALL",
  "name": "Everything"
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The Superadministrator role belongs only to the locked Superadministrator position.",
  "code": "Identity.SuperadministratorRole",
  "traceId": "0e221bb281ccfbcbfdc97893b488df05"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles/6/copy`

```json
{
  "code": "RZDNRE_ADMIN",
  "name": "Twice"
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "This code is already used.",
  "code": "Identity.CodeTaken",
  "traceId": "bd2334073ead852dd2345b55528a1ca6"
}
```

## `POST /api/v1/identity/roles/{id}/reset`

**Typical: 200**

Request: `POST /api/v1/identity/roles/5/reset` with `If-Match: "2334"`

Response: `200`

```json
{
  "id": 5,
  "code": "SPONSOR",
  "name": "Sponsor (edited)",
  "description": "Approves large purchase orders, reads the audit trail.",
  "permissions": [
    "Audit.Log.View",
    "Fleet.Customer.View",
    "Fleet.Machine.View"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [
    "COMMERCIAL_DIRECTOR",
    "MANAGING_DIRECTOR",
    "T_7AC6E3D30C35"
  ],
  "hasDefault": true,
  "isDefault": true,
  "upgradePending": null,
  "version": "2336"
}
```

**Error: 422**

Request: `POST /api/v1/identity/roles/12/reset` with `If-Match: "2106"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Only a seeded role has a default permission set to reset to.",
  "code": "Identity.NoDefaultRole",
  "traceId": "6ee633a08b7ff0389f26101055851ec5"
}
```

**Error: 403**

Request: `POST /api/v1/identity/roles/4/reset` with `If-Match: "804"`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "You cannot change a role you hold: someone else must grant you rights.",
  "code": "SS301",
  "traceId": "f18b1b282b7c2c7772aaec24fb09fe95"
}
```

## `POST /api/v1/identity/roles/{id}/restore`

**Error: 401**

Request: `POST /api/v1/identity/roles/1/restore`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "540635282eb67900706ff86a53053735",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/users/{id}/anonymise`

**Typical: 200**

Request: `POST /api/v1/identity/users/056ad8ab-2faf-49ce-8de7-67990c94c889/anonymise`

Response: `200`

```json
{
  "id": "056ad8ab-2faf-49ce-8de7-67990c94c889",
  "userName": "anon_79e5c3a902d8",
  "fullNameMasked": "A. E.",
  "emailMasked": null,
  "isActive": false,
  "isLockedOut": false,
  "isAnonymised": true,
  "homeWarehouseId": null,
  "roles": [],
  "brands": [],
  "lastLoginAt": null,
  "employeeId": "288e1e06-a2be-4112-9ecc-82099fd1764e",
  "employeeCode": "E268084",
  "positionName": "Position locked",
  "rights": [],
  "withoutEffect": [
    {
      "kind": "Role",
      "value": "SERVICE_ENGINEER",
      "origin": "Position",
      "originName": "Position locked"
    }
  ],
  "inactiveReason": "The employee has left or was anonymised."
}
```

**Error: 403**

Request: `POST /api/v1/identity/users/783e0bf7-e7a0-4f78-9294-d4e8b94db60c/anonymise`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "Administrators cannot anonymise themselves",
  "code": "SS301",
  "traceId": "4eb06c2afaa0d7f34c53232a0a40695d"
}
```

**Error: 401**

Request: `POST /api/v1/identity/users/00000000-0000-4000-8000-000000000001/anonymise`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "636a8c6f52e1bba6463e794979e5f59c",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/users/{id}/deactivate`

**Typical: 200**

Request: `POST /api/v1/identity/users/056ad8ab-2faf-49ce-8de7-67990c94c889/deactivate`

Response: `200`

```json
{
  "id": "056ad8ab-2faf-49ce-8de7-67990c94c889",
  "userName": "ua2dcf5f.locked",
  "fullNameMasked": "T. P.",
  "emailMasked": null,
  "isActive": false,
  "isLockedOut": false,
  "isAnonymised": false,
  "homeWarehouseId": null,
  "roles": [],
  "brands": [],
  "lastLoginAt": null,
  "employeeId": "288e1e06-a2be-4112-9ecc-82099fd1764e",
  "employeeCode": "E268084",
  "positionName": "Position locked",
  "rights": [],
  "withoutEffect": [
    {
      "kind": "Role",
      "value": "SERVICE_ENGINEER",
      "origin": "Position",
      "originName": "Position locked"
    }
  ],
  "inactiveReason": "The account is locked by an administrator."
}
```

**Error: 422**

Request: `POST /api/v1/identity/users/783e0bf7-e7a0-4f78-9294-d4e8b94db60c/deactivate`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "You cannot deactivate yourself or remove your own Administrator role.",
  "code": "Identity.OwnAdministration",
  "traceId": "c9295927d09734949ff60feca1c3ff38"
}
```

**Error: 409**

Request: `POST /api/v1/identity/users/96207ee3-4b2f-4212-8b34-c4f959eebe39/deactivate`

```json
{}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The last active superadministrator cannot be removed, deactivated or anonymised.",
  "code": "Identity.LastSuperadministrator",
  "traceId": "4c533ec20b65fe9af2625c8f430a2262"
}
```

## `POST /api/v1/identity/users/{id}/unlock`

**Typical: 200**

Request: `POST /api/v1/identity/users/056ad8ab-2faf-49ce-8de7-67990c94c889/unlock`

Response: `200`

```json
{
  "id": "056ad8ab-2faf-49ce-8de7-67990c94c889",
  "userName": "ua2dcf5f.locked",
  "fullNameMasked": "T. P.",
  "emailMasked": null,
  "isActive": true,
  "isLockedOut": false,
  "isAnonymised": false,
  "homeWarehouseId": null,
  "roles": [
    "SERVICE_ENGINEER"
  ],
  "brands": [],
  "lastLoginAt": null,
  "employeeId": "288e1e06-a2be-4112-9ecc-82099fd1764e",
  "employeeCode": "E268084",
  "positionName": "Position locked",
  "rights": [
    {
      "kind": "Role",
      "value": "SERVICE_ENGINEER",
      "origin": "Position",
      "originName": "Position locked"
    }
  ],
  "withoutEffect": [],
  "inactiveReason": null
}
```

**Error: 422**

Request: `POST /api/v1/identity/users/056ad8ab-2faf-49ce-8de7-67990c94c889/unlock`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The user was anonymised and cannot be changed.",
  "code": "Identity.Anonymised",
  "traceId": "d2a8c61b090441b11eebc9a71a915264"
}
```

**Error: 401**

Request: `POST /api/v1/identity/users/00000000-0000-4000-8000-000000000001/unlock`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "2766ad8b1c05e9070f6dd651ef8794b9",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/identity/employees/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/employees/49d4be8b-5843-4412-9814-4ea073ce5ebc` with `If-Match: "2274"`

```json
{
  "fullName": "Test User",
  "email": null,
  "phone": null,
  "positionId": 5,
  "hiredOn": null
}
```

Response: `200`

```json
{
  "id": "49d4be8b-5843-4412-9814-4ea073ce5ebc",
  "code": "E115087",
  "fullName": "Test User",
  "email": null,
  "phone": null,
  "positionId": 5,
  "positionCode": "INVENTORY_PLANNER",
  "positionName": "Inventory planner",
  "hiredOn": null,
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": "sfd8cff.staff",
  "version": "2277"
}
```

**Error: 403**

Request: `PUT /api/v1/identity/employees/30182cb7-7260-4bf1-8ef5-f72875436a53` with `If-Match: "2011"`

```json
{
  "fullName": "Test User",
  "email": null,
  "phone": null,
  "positionId": 5,
  "hiredOn": null
}
```

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "You cannot change your own position or its role template: someone else must grant you rights.",
  "code": "SS301",
  "traceId": "caf219618a072dd77167341caf8c44c9"
}
```

**Error: 401**

Request: `PUT /api/v1/identity/employees/00000000-0000-4000-8000-000000000001`

```json
{}
```

Response: `401`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.2",
  "title": "Unauthorized",
  "status": 401,
  "traceId": "c73976ab0a02c0ca50869fbec0c392cc",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/identity/positions/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/positions/17` with `If-Match: "1273"`

```json
{
  "name": "Position planners",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER",
    "SPONSOR"
  ]
}
```

Response: `200`

```json
{
  "id": 17,
  "code": "UA79F2F0_PLANNERS",
  "name": "Position planners",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER",
    "SPONSOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 1,
  "version": "1278"
}
```

**Error: 422**

Request: `PUT /api/v1/identity/positions/8` with `If-Match: "929"`

```json
{
  "name": "Renamed",
  "description": null,
  "roles": []
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "This built-in position is locked: it cannot be changed or archived.",
  "code": "Identity.PositionLocked",
  "traceId": "ebf9d611b4ff13e6631ab5b31a36386b"
}
```

**Error: 409**

Request: `PUT /api/v1/identity/positions/17` with `If-Match: "1273"`

```json
{
  "name": "Stale write",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER"
  ]
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The record was changed by someone else. Reload it and try again.",
  "code": "Database.ConcurrencyConflict",
  "traceId": "798a626175893f8fcc6d57f0ea1a0f52"
}
```

## `PUT /api/v1/identity/roles/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/roles/17` with `If-Match: "2322"`

```json
{
  "name": "Deputy administrator",
  "description": null,
  "permissions": [
    "Organisation.Role.View"
  ]
}
```

Response: `200`

```json
{
  "id": 17,
  "code": "RZDNRE_ADMIN",
  "name": "Deputy administrator",
  "description": null,
  "permissions": [
    "Organisation.Role.View"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2324"
}
```

**Error: 422**

Request: `PUT /api/v1/identity/roles/7` with `If-Match: "929"`

```json
{
  "name": "Less",
  "description": null,
  "permissions": []
}
```

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "This built-in role is locked: it cannot be changed or archived.",
  "code": "Identity.RoleLocked",
  "traceId": "5e5ff19afe17c19ae3223aed3807f8c2"
}
```

**Error: 409**

Request: `PUT /api/v1/identity/roles/10` with `If-Match: "2057"`

```json
{
  "name": "Helper",
  "description": null,
  "permissions": [
    "Procurement.Supplier.Edit"
  ]
}
```

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "Separation of duties: Procurement.PurchaseOrder.Create and Procurement.Supplier.Edit cannot be held together (ADR 0028).",
  "code": "Identity.DutyConflict",
  "traceId": "d62a953a6aa4dce8aa3f8b3f4d7a17c5"
}
```
