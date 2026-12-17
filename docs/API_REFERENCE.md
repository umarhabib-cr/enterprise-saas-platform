# API Reference

Local Compose base URL: `http://localhost:8080`.

The API is implemented with ASP.NET Core Minimal APIs. JSON request/response property names use the standard camelCase web defaults.

## Authentication

Protected routes require a JWT access token in the Authorization header:

~~~http
Authorization: Bearer YOUR_ACCESS_TOKEN
~~~

Tokens are signed using HMAC SHA-256, expire after one hour, and are validated for issuer, audience, signature, and lifetime. The tenant ID and role are read from validated claims.

## Endpoints

### Health and API information

#### `GET /`

No authentication required.

Example response:

~~~json
{
  "name": "Enterprise SaaS Platform API",
  "version": "1.0.0"
}
~~~

#### `GET /health`

No bearer token required. Uses ASP.NET Core health checks with an Entity Framework Core database-context check, so it reports whether the API can reach its configured PostgreSQL database.

A healthy response indicates the API's database health check passed. Redis is not part of this health check.

### Register an organization

#### `POST /api/v1/auth/register`

Creates a tenant and the first Owner user for that tenant.

Request:

~~~http
POST /api/v1/auth/register
Content-Type: application/json
~~~

~~~json
{
  "tenantName": "Acme Studio",
  "fullName": "Alex Morgan",
  "email": "alex@example.com",
  "password": "a-long-local-password"
}
~~~

Validation:
- `tenantName` is required and must be no longer than 120 characters.
- `fullName` is required and must be no longer than 120 characters.
- `email` is required and must be no longer than 254 characters.
- `password` must contain at least 12 characters.
- Email is trimmed and normalized to lowercase.
- Email addresses are globally unique in the current database model.

Successful response (`200 OK`):

~~~json
{
  "accessToken": "JWT_ACCESS_TOKEN",
  "expiresAt": "2026-12-18T12:00:00+00:00",
  "email": "alex@example.com",
  "fullName": "Alex Morgan",
  "role": "Owner",
  "tenantId": "00000000-0000-0000-0000-000000000000"
}
~~~

The token and identifiers above are illustrative only.

Possible responses:
- `200 OK` — tenant and first user created.
- `409 Conflict` — an account with that email already exists.
- `400 Bad Request` — request validation failed.
- `500 Internal Server Error` — unexpected server failure; the response does not expose internal exception details.

### Sign in

#### `POST /api/v1/auth/login`

Authenticates an existing user.

Request:

~~~json
{
  "email": "alex@example.com",
  "password": "a-long-local-password"
}
~~~

Successful response (`200 OK`) uses the same response fields as registration: `accessToken`, `expiresAt`, `email`, `fullName`, `role`, and `tenantId`.

Possible responses:
- `200 OK` — credentials accepted and a new one-hour access token returned.
- `400 Bad Request` — email or password missing.
- `401 Unauthorized` — email not found or password incorrect.

### Get the current identity

#### `GET /api/v1/me`

Requires a valid bearer token.

~~~http
GET /api/v1/me
Authorization: Bearer YOUR_ACCESS_TOKEN
~~~

Example response:

~~~json
{
  "subject": "00000000-0000-0000-0000-000000000000",
  "tenantId": "00000000-0000-0000-0000-000000000000",
  "role": "Owner"
}
~~~

The values come from the validated JWT claims. The endpoint does not accept a tenant ID from the caller.

### List workspaces

#### `GET /api/v1/workspaces`

Requires a valid bearer token. Returns only workspaces whose `TenantId` matches the tenant claim in the token.

~~~http
GET /api/v1/workspaces
Authorization: Bearer YOUR_ACCESS_TOKEN
~~~

Example response:

~~~json
[
  {
    "id": "00000000-0000-0000-0000-000000000000",
    "name": "Operations",
    "createdAt": "2026-12-18T12:00:00+00:00"
  }
]
~~~

An account without a valid tenant ID in its claims receives an empty list from the current workspace service.

### Create a workspace

#### `POST /api/v1/workspaces`

Requires a valid bearer token and the `Owner` or `Admin` role.

Request:

~~~http
POST /api/v1/workspaces
Authorization: Bearer YOUR_ACCESS_TOKEN
Content-Type: application/json
~~~

~~~json
{
  "name": "Operations"
}
~~~

Validation:
- `name` is required.
- `name` must be no longer than 120 characters.
- Leading and trailing whitespace is trimmed.
- Workspace names are unique within a tenant at the database index level.

Successful response (`201 Created`):

~~~json
{
  "id": "00000000-0000-0000-0000-000000000000",
  "name": "Operations",
  "createdAt": "2026-12-18T12:00:00+00:00"
}
~~~

Possible responses:
- `201 Created` — workspace created.
- `400 Bad Request` — name missing or too long.
- `401 Unauthorized` — token missing, invalid, or expired.
- `403 Forbidden` — authenticated user does not have the `Owner` or `Admin` role.
- `500 Internal Server Error` — unexpected failure.

The API currently does not implement workspace detail, update, or delete endpoints.

## cURL examples

Register:

~~~bash
curl -X POST http://localhost:8080/api/v1/auth/register \
  -H "Content-Type: application/json" \
  -d '{"tenantName":"Acme Studio","fullName":"Alex Morgan","email":"alex@example.com","password":"a-long-local-password"}'
~~~

After copying the returned `accessToken` into an environment variable, call the protected routes:

~~~bash
export TOKEN='paste-the-returned-access-token'
curl http://localhost:8080/api/v1/me \
  -H "Authorization: Bearer $TOKEN"

curl http://localhost:8080/api/v1/workspaces \
  -H "Authorization: Bearer $TOKEN"

curl -X POST http://localhost:8080/api/v1/workspaces \
  -H "Authorization: Bearer $TOKEN" \
  -H "Content-Type: application/json" \
  -d '{"name":"Operations"}'
~~~

PowerShell users can set the token with:

~~~powershell
$env:TOKEN = "paste-the-returned-access-token"
Invoke-RestMethod -Uri "http://localhost:8080/api/v1/me" -Headers @{ Authorization = "Bearer $env:TOKEN" }
~~~

## Swagger UI

When the API is running with `ASPNETCORE_ENVIRONMENT=Development`, open:

http://localhost:8080/swagger

Swagger is not enabled by the current API configuration outside Development.

## Error handling notes

Unexpected API errors are returned as a generic `application/problem+json` response. Detailed exception messages are intentionally not returned to the caller.

The current implementation does not yet provide a consistent, documented error schema for every validation and persistence failure. For example, a duplicate workspace name can currently surface as a database constraint error rather than a tailored conflict response. Standardized error mapping is a follow-up implementation task.
