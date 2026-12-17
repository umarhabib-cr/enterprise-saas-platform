# API Reference

Local Compose base URL: http://localhost:8080. JSON uses camelCase property names.

## Authentication

Protected routes require an Authorization header with a Bearer access token. Access tokens expire after one hour. Refresh tokens are random opaque values; only SHA-256 hashes are stored. Refresh rotates the submitted token and rejects reuse. Logout revokes the supplied refresh token. Already-issued access tokens remain valid until expiry.

Tenant ID and role are read from validated JWT claims, not request payloads.

## Public authentication endpoints

### POST /api/v1/auth/register

~~~json
{
  "tenantName": "Acme Studio",
  "fullName": "Alex Morgan",
  "email": "alex@example.com",
  "password": "a-long-local-password"
}
~~~

Password must be at least 12 characters. Email is normalized and globally unique. A new tenant and Owner user are created. Response: 202 Accepted with a generic verification-required message. Verification links expire after 24 hours. Development without a configured provider logs a preview link.

### POST /api/v1/auth/verify-email

~~~json
{ "token": "TOKEN_FROM_EMAIL_LINK" }
~~~

Returns 200 on success; 400 if the token is invalid, expired, or already used.

### POST /api/v1/auth/resend-verification

~~~json
{ "email": "alex@example.com" }
~~~

Returns 202 with a generic message whether or not the account needs a new link.

### POST /api/v1/auth/login

~~~json
{ "email": "alex@example.com", "password": "a-long-local-password" }
~~~

Email must be verified. Success returns accessToken, expiresAt, refreshToken, refreshTokenExpiresAt, email, fullName, role, and tenantId. Invalid credentials or an unverified account return 401.

### POST /api/v1/auth/refresh

~~~json
{ "refreshToken": "OPAQUE_REFRESH_TOKEN" }
~~~

Returns a new access token and refresh token. The submitted token is revoked. Expired, revoked, unknown, or reused tokens return 401.

### POST /api/v1/auth/logout

~~~json
{ "refreshToken": "OPAQUE_REFRESH_TOKEN" }
~~~

Revokes the supplied refresh token. Returns 200. The access JWT remains valid until its expiry.

### POST /api/v1/auth/password/forgot

~~~json
{ "email": "alex@example.com" }
~~~

Returns a generic 202 response to reduce account enumeration. Existing accounts receive a single-use reset link valid for one hour.

### POST /api/v1/auth/password/reset

~~~json
{
  "token": "TOKEN_FROM_RESET_LINK",
  "password": "a-new-password-with-12-plus"
}
~~~

New password must be at least 12 characters. Success changes the password and revokes all active refresh tokens. Invalid/expired tokens return 400.

### POST /api/v1/auth/invitations/accept

~~~json
{
  "token": "INVITATION_TOKEN",
  "fullName": "Taylor Lee",
  "password": "a-new-password-with-12-plus"
}
~~~

Creates a user in the inviting tenant. Invitation possession verifies the email. Invitations expire after seven days and can be accepted once. A successful response is the normal authenticated session shape.

## Current identity

### GET /api/v1/me

Requires authentication. Returns subject, tenantId, role, and email.

## Organization and members

All organization routes use the tenant from the validated token.

- **GET /api/v1/tenant** — authenticated; view organization.
- **PATCH /api/v1/tenant** — Owner only; body: { "name": "New organization name" }. Name max 120 characters; returns 204.
- **GET /api/v1/tenant/members** — Owner/Admin; lists tenant users and their roles/last login.
- **POST /api/v1/tenant/invitations** — Owner/Admin; body: { "email": "teammate@example.com", "role": "Member" }. Roles are Member or Admin. Admin can invite Members only; Owner can invite either. Returns 201.
- **PUT /api/v1/tenant/members/{memberId}/role** — Owner only; body: { "role": "Admin" }. Only Admin and Member can be assigned. Owner cannot be changed or self-demoted.
- **DELETE /api/v1/tenant/members/{memberId}** — Owner only; cannot remove Owner or self.
- **GET /api/v1/tenant/audit?take=30** — Owner/Admin; most recent tenant-scoped events. Take is clamped to 1–100.

## Workspaces

All workspace records are scoped to the current tenant. Create, update, and delete require Owner/Admin.

- **GET /api/v1/workspaces** — list current tenant workspaces.
- **GET /api/v1/workspaces/{id}** — get a workspace; cross-tenant IDs return 404.
- **POST /api/v1/workspaces** — create; body: { "name": "Operations" }; returns 201.
- **PUT /api/v1/workspaces/{id}** — update name; same body shape; returns 200.
- **DELETE /api/v1/workspaces/{id}** — delete; returns 204.

Workspace names are limited to 120 characters and unique within a tenant. Duplicate names return 409.

## Health and diagnostics

- **GET /** — API name and version.
- **GET /health** — EF Core database health check. Redis is not included in the health response.
- Swagger is available at http://localhost:8080/swagger only in Development.

## Rate limits

Auth endpoints are rate-limited by client IP and route. Standard auth operations allow 15 requests per minute; password-related operations allow 5 per minute. Redis stores counters when reachable; otherwise counters are local to the API process and reset on restart.

## Email configuration

Set RESEND_API_KEY to enable Resend delivery, and EMAIL_FROM to a verified sender. Without a provider key in Development, verification/reset/invitation preview links are written to API logs. Provider setup is described in the Setup Guide.

## Error handling

Unexpected failures return generic application/problem+json responses. Validation uses 400, authentication 401, role policy 403, missing tenant-scoped resources 404, and duplicate workspace names 409.
