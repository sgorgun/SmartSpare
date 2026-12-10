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
  "traceId": "40de06b7fd73ee15dfafbfe603b9232c",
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
  "traceId": "e7dc1d7bd8e4684a8b0e565c6c8ed89c",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/employees/{id}`

**Typical: 200**

Request: `GET /api/v1/identity/employees/d03cafaf-d8ae-475f-9eac-30cb37f32f25`

Response: `200` with `ETag: "2046"`

```json
{
  "id": "d03cafaf-d8ae-475f-9eac-30cb37f32f25",
  "code": "E672290",
  "fullName": "Test User",
  "email": null,
  "phone": null,
  "positionId": 44,
  "positionCode": "T_D03CAFAFD8AE",
  "positionName": "Test position",
  "hiredOn": null,
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": "roxnbm.admin",
  "version": "2046"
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
  "traceId": "4a273e49c100c8514b1a36ae43ea56c6",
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
  "traceId": "f4264bc09d844957f6af2f4030823bed",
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
  "traceId": "1bebdddb73a228daf250db6b6af82f51",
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
  "traceId": "1c8a92a4062d29deae12ab99f5e54a5f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/positions/{id}`

**Typical: 200**

Request: `GET /api/v1/identity/positions/44`

Response: `200` with `ETag: "2046"`

```json
{
  "id": 44,
  "code": "T_D03CAFAFD8AE",
  "name": "Test position",
  "description": null,
  "roles": [
    "ADMINISTRATOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 1,
  "version": "2046"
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
  "traceId": "b72bbd1d6d832177ec9b30f89697cc55",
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
  "traceId": "db69ace173f800d9f6f5eb1cf83ea884",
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
  "traceId": "c472815aa7ad761098a4471490f92c3f",
  "code": "SS-AUTH-003"
}
```

## `GET /api/v1/identity/users`

**Typical: 200**

Request: `GET /api/v1/identity/users?search=ua23e3f0.self`

Response: `200`

```json
{
  "items": [
    {
      "id": "0ce069dd-9619-4c6e-b9fd-a7206a6cb3fd",
      "userName": "ua23e3f0.self",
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
      "employeeId": "cb95f57c-9b7b-48ed-8cd9-d42dba28e88d",
      "employeeCode": "E383943",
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
  "traceId": "e1e761d1f73e2aed158549268be26945",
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
  "traceId": "93a2704380d4bc833e5958ef95d363ae",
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
  "traceId": "a0eba128b3ecd96afdba7e5ba63ae535",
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

Response: `201` with `Location: /api/v1/identity/employees/8e244aa3-301d-42e1-855c-7933602c83f6`

```json
{
  "id": "8e244aa3-301d-42e1-855c-7933602c83f6",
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
  "version": "2509"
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
  "traceId": "74a3f96d99452f04310a2f10b1312bc6",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/employees/{id}/account`

**Typical: 201**

Request: `POST /api/v1/identity/employees/8e244aa3-301d-42e1-855c-7933602c83f6/account`

```json
{
  "userName": "leaving.keeper",
  "password": "<password>"
}
```

Response: `201` with `Location: /api/v1/identity/employees/8e244aa3-301d-42e1-855c-7933602c83f6`

```json
{
  "id": "8e244aa3-301d-42e1-855c-7933602c83f6",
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
  "version": "2509"
}
```

**Error: 409**

Request: `POST /api/v1/identity/employees/a7121820-9ba1-46e5-a986-5efd3403b4ae/account`

```json
{
  "userName": "uaecd728.other",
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
  "traceId": "8299dd311fb2eed06aaad709b6c37da5"
}
```

**Error: 400**

Request: `POST /api/v1/identity/employees/fda324bb-ad38-4fb9-8429-70386def6a91/account`

```json
{
  "userName": "uaecd728.weak",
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
  "traceId": "b9473c6bdcf39e4ad533ccdd5b530f2f"
}
```

## `POST /api/v1/identity/employees/{id}/anonymise`

**Typical: 200**

Request: `POST /api/v1/identity/employees/47eebe8d-1122-491b-83d6-c0e18f5e05de/anonymise`

Response: `200`

```json
{
  "id": "47eebe8d-1122-491b-83d6-c0e18f5e05de",
  "code": "E983481",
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
  "accountUserName": "anon_269c9c513e24",
  "version": "1161"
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
  "traceId": "0b52e12b781a200e3d9d4c9605ceef33",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/employees/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/identity/employees/57590be4-4704-4cab-bba3-49c7ed8fd0f9/archive` with `If-Match: "1470"`

```json
{
  "leftOn": "2026-12-10"
}
```

Response: `200`

```json
{
  "id": "57590be4-4704-4cab-bba3-49c7ed8fd0f9",
  "code": "E91624",
  "fullName": "Example Employee LUCNVR",
  "email": null,
  "phone": null,
  "positionId": 31,
  "positionCode": "EX_LUCNVR",
  "positionName": "Example position LUCNVR",
  "hiredOn": null,
  "leftOn": "2026-12-10",
  "isArchived": true,
  "isAnonymised": false,
  "accountUserName": null,
  "version": "1473"
}
```

**Error: 422**

Request: `POST /api/v1/identity/employees/cb95f57c-9b7b-48ed-8cd9-d42dba28e88d/archive` with `If-Match: "1304"`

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
  "traceId": "52eb1889b1b1368f1a963fbd18f69654"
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
  "traceId": "592cbaa365e0ed99a53477699cfecbba"
}
```

## `POST /api/v1/identity/employees/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/identity/employees/57590be4-4704-4cab-bba3-49c7ed8fd0f9/restore` with `If-Match: "1473"`

Response: `200`

```json
{
  "id": "57590be4-4704-4cab-bba3-49c7ed8fd0f9",
  "code": "E91624",
  "fullName": "Example Employee LUCNVR",
  "email": null,
  "phone": null,
  "positionId": 31,
  "positionCode": "EX_LUCNVR",
  "positionName": "Example position LUCNVR",
  "hiredOn": null,
  "leftOn": null,
  "isArchived": false,
  "isAnonymised": false,
  "accountUserName": null,
  "version": "1476"
}
```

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
  "traceId": "5497b0ec4ef599dab02c623bfbdd9bb7",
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
  "traceId": "206ca412c0da87e425d56a66d25f9fe5"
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
  "traceId": "a4762d0b85d3cfb46a512642cdfbeeb1",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/positions`

**Typical: 201**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "UAECD728_TAKEN",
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
  "code": "UAECD728_TAKEN",
  "name": "Position taken",
  "description": null,
  "roles": [
    "SPONSOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 0,
  "version": "1332"
}
```

**Error: 422**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "RDUHNR_OLD",
  "name": "Old",
  "description": null,
  "roles": [
    "RDUHNR_UNUSED"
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
  "traceId": "00a29d6404f585501c08b87e5a0dc7cb"
}
```

**Error: 409**

Request: `POST /api/v1/identity/positions`

```json
{
  "code": "RQYCDH_BUYER",
  "name": "Buyer",
  "description": null,
  "roles": [
    "BRAND_MANAGER",
    "RQYCDH_SUPPLIER"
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
  "traceId": "924b0eacaf6cf60a65913c672c7fb52c"
}
```

## `POST /api/v1/identity/positions/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/identity/positions/31/archive` with `If-Match: "1461"`

Response: `200`

```json
{
  "id": 31,
  "code": "EX_LUCNVR",
  "name": "Example position LUCNVR",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER"
  ],
  "isLocked": false,
  "isArchived": true,
  "activeEmployees": 0,
  "version": "1463"
}
```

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
  "traceId": "961c51d410eff48002578d67ddab99af"
}
```

**Error: 409**

Request: `POST /api/v1/identity/positions/12/archive` with `If-Match: "1185"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The position cannot be archived while active employees hold it.",
  "code": "SS501",
  "traceId": "a0510087e951da18c8c38c97dddd0cb1"
}
```

## `POST /api/v1/identity/positions/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/identity/positions/31/restore` with `If-Match: "1463"`

Response: `200`

```json
{
  "id": 31,
  "code": "EX_LUCNVR",
  "name": "Example position LUCNVR",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 0,
  "version": "1467"
}
```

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
  "traceId": "c157602033e7a2d21bee2a8e10c7b293",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles`

**Typical: 201**

Request: `POST /api/v1/identity/roles`

```json
{
  "code": "RDUHNR_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": []
}
```

Response: `201` with `Location: /api/v1/identity/roles/16`

```json
{
  "id": 16,
  "code": "RDUHNR_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": [],
  "isLocked": false,
  "isArchived": false,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2230"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles`

```json
{
  "code": "RXMFHC_CLERK",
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
  "traceId": "0f6e17a060b2a070cd62c7100d4a66c2"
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
  "traceId": "95eafe3e211cf832bb19359eadb0b223",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/archive`

**Typical: 200**

Request: `POST /api/v1/identity/roles/16/archive` with `If-Match: "2230"`

Response: `200`

```json
{
  "id": 16,
  "code": "RDUHNR_UNUSED",
  "name": "UNUSED",
  "description": null,
  "permissions": [],
  "isLocked": false,
  "isArchived": true,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "2232"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles/15/archive` with `If-Match: "2227"`

Response: `409`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.10",
  "title": "Conflict",
  "status": 409,
  "detail": "The role cannot be archived while a position's role template holds it.",
  "code": "SS501",
  "traceId": "20c35bc8072be1dacd05ef4793030592"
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
  "traceId": "55934cb7896b3a7d4bca9dad403efe3a",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/confirm-upgrade`

**Typical: 200**

Request: `POST /api/v1/identity/roles/5/confirm-upgrade` with `If-Match: "2197"`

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
    "T_0FB09285F93D"
  ],
  "hasDefault": true,
  "isDefault": true,
  "upgradePending": null,
  "version": "2199"
}
```

**Error: 422**

Request: `POST /api/v1/identity/roles/5/confirm-upgrade` with `If-Match: "2199"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "No upgrade change of this role is waiting for confirmation.",
  "code": "Identity.NoUpgradePending",
  "traceId": "9175adcbc2e422bd5afcac2abce52f41"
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
  "traceId": "1987cde55ed63831323bd3ab0e8a2ee8",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/roles/{id}/copy`

**Typical: 201**

Request: `POST /api/v1/identity/roles/6/copy`

```json
{
  "code": "RJPQXH_ADMIN",
  "name": "Deputy administrator"
}
```

Response: `201` with `Location: /api/v1/identity/roles/18`

```json
{
  "id": 18,
  "code": "RJPQXH_ADMIN",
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
  "code": "RJPQXH_ALL",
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
  "traceId": "c81f0ce944bbd832718f5e9b21e87ee0"
}
```

**Error: 409**

Request: `POST /api/v1/identity/roles/6/copy`

```json
{
  "code": "RJPQXH_ADMIN",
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
  "traceId": "8bbce2652a899074bc9ed0b551a5e8a4"
}
```

## `POST /api/v1/identity/roles/{id}/reset`

**Typical: 200**

Request: `POST /api/v1/identity/roles/5/reset` with `If-Match: "2330"`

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
    "T_0FB09285F93D"
  ],
  "hasDefault": true,
  "isDefault": true,
  "upgradePending": null,
  "version": "2332"
}
```

**Error: 422**

Request: `POST /api/v1/identity/roles/13/reset` with `If-Match: "2125"`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "Only a seeded role has a default permission set to reset to.",
  "code": "Identity.NoDefaultRole",
  "traceId": "d512843ad3b56444ed9dd020454d5509"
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
  "traceId": "17d066a15a31dd16152d5aaf4afbc8bd"
}
```

## `POST /api/v1/identity/roles/{id}/restore`

**Typical: 200**

Request: `POST /api/v1/identity/roles/8/restore` with `If-Match: "1483"`

Response: `200`

```json
{
  "id": 8,
  "code": "EXAMPLE_LUCNVR",
  "name": "Example role LUCNVR",
  "description": null,
  "permissions": [
    "Inventory.Part.View"
  ],
  "isLocked": false,
  "isArchived": false,
  "positions": [],
  "hasDefault": false,
  "isDefault": false,
  "upgradePending": null,
  "version": "1485"
}
```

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
  "traceId": "7ae3aeeec4027fd1cfd8be4d9c6f4b03",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/users/{id}/anonymise`

**Typical: 200**

Request: `POST /api/v1/identity/users/8db21243-7e87-46a7-ba83-0858da795f27/anonymise`

Response: `200`

```json
{
  "id": "8db21243-7e87-46a7-ba83-0858da795f27",
  "userName": "anon_c506387a4cc9",
  "fullNameMasked": "A. E.",
  "emailMasked": null,
  "isActive": false,
  "isLockedOut": false,
  "isAnonymised": true,
  "homeWarehouseId": null,
  "roles": [],
  "brands": [],
  "lastLoginAt": null,
  "employeeId": "688e2278-679e-4d8d-8a7c-f5538e1858b9",
  "employeeCode": "E510227",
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

Request: `POST /api/v1/identity/users/0ce069dd-9619-4c6e-b9fd-a7206a6cb3fd/anonymise`

Response: `403`

```json
{
  "type": "https://tools.ietf.org/html/rfc9110#section-15.5.4",
  "title": "Operation not permitted",
  "status": 403,
  "detail": "Administrators cannot anonymise themselves",
  "code": "SS301",
  "traceId": "dca06c267bdc900c1442a2650bea65c2"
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
  "traceId": "79ea73f0b67172de3f35249d3d66ec95",
  "code": "SS-AUTH-003"
}
```

## `POST /api/v1/identity/users/{id}/deactivate`

**Typical: 200**

Request: `POST /api/v1/identity/users/8db21243-7e87-46a7-ba83-0858da795f27/deactivate`

Response: `200`

```json
{
  "id": "8db21243-7e87-46a7-ba83-0858da795f27",
  "userName": "ua5073a2.locked",
  "fullNameMasked": "T. P.",
  "emailMasked": null,
  "isActive": false,
  "isLockedOut": false,
  "isAnonymised": false,
  "homeWarehouseId": null,
  "roles": [],
  "brands": [],
  "lastLoginAt": null,
  "employeeId": "688e2278-679e-4d8d-8a7c-f5538e1858b9",
  "employeeCode": "E510227",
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

Request: `POST /api/v1/identity/users/0ce069dd-9619-4c6e-b9fd-a7206a6cb3fd/deactivate`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "You cannot deactivate yourself or remove your own Administrator role.",
  "code": "Identity.OwnAdministration",
  "traceId": "e9b77811804455e21cc9f9362527487a"
}
```

**Error: 409**

Request: `POST /api/v1/identity/users/355e83bc-7a28-47ca-a18c-9568b6c5b88a/deactivate`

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
  "traceId": "4a7c013cc0fff568fb1064ad6ab36d99"
}
```

## `POST /api/v1/identity/users/{id}/unlock`

**Typical: 200**

Request: `POST /api/v1/identity/users/8db21243-7e87-46a7-ba83-0858da795f27/unlock`

Response: `200`

```json
{
  "id": "8db21243-7e87-46a7-ba83-0858da795f27",
  "userName": "ua5073a2.locked",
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
  "employeeId": "688e2278-679e-4d8d-8a7c-f5538e1858b9",
  "employeeCode": "E510227",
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

Request: `POST /api/v1/identity/users/8db21243-7e87-46a7-ba83-0858da795f27/unlock`

Response: `422`

```json
{
  "type": "https://tools.ietf.org/html/rfc4918#section-11.2",
  "title": "Business rule violated",
  "status": 422,
  "detail": "The user was anonymised and cannot be changed.",
  "code": "Identity.Anonymised",
  "traceId": "e1c74aaea9a7ce4233e495b77deb8b18"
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
  "traceId": "dbae7981c5317ed0dddf6d89f812c549",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/identity/employees/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/employees/778e8156-aea7-487e-83ef-99ae5bfe5b44` with `If-Match: "2268"`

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
  "id": "778e8156-aea7-487e-83ef-99ae5bfe5b44",
  "code": "E333181",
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
  "accountUserName": "s1457ec.staff",
  "version": "2271"
}
```

**Error: 403**

Request: `PUT /api/v1/identity/employees/d03cafaf-d8ae-475f-9eac-30cb37f32f25` with `If-Match: "2046"`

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
  "traceId": "32a8f0b1c40a573b053ee8e0b4bc50a8"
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
  "traceId": "d78735f515029ce50d2d83acca1959fc",
  "code": "SS-AUTH-003"
}
```

## `PUT /api/v1/identity/positions/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/positions/17` with `If-Match: "1274"`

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
  "code": "UAF275E6_PLANNERS",
  "name": "Position planners",
  "description": null,
  "roles": [
    "INVENTORY_PLANNER",
    "SPONSOR"
  ],
  "isLocked": false,
  "isArchived": false,
  "activeEmployees": 1,
  "version": "1279"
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
  "traceId": "d9ced4f71f53fc724810c56494697657"
}
```

**Error: 409**

Request: `PUT /api/v1/identity/positions/17` with `If-Match: "1274"`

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
  "traceId": "70b0a59f9906baa6acbf9882d8e5a647"
}
```

## `PUT /api/v1/identity/roles/{id}`

**Typical: 200**

Request: `PUT /api/v1/identity/roles/18` with `If-Match: "2322"`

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
  "id": 18,
  "code": "RJPQXH_ADMIN",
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
  "traceId": "f2edb8410ef067a7ff48585a6b576b1c"
}
```

**Error: 409**

Request: `PUT /api/v1/identity/roles/11` with `If-Match: "2079"`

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
  "traceId": "200d46296098556e1eddc1dfd7e46aae"
}
```
