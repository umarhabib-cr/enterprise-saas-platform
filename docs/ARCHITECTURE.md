# Architecture

## System overview

The React + TypeScript browser client calls an ASP.NET Core 10 Minimal API. PostgreSQL persists tenants, users, workspaces, invitations, refresh tokens, and audit events. Redis stores distributed authentication rate-limit counters when reachable.

~~~mermaid
flowchart TB
    Browser["React dashboard"] -->|"JSON + access JWT"| API["ASP.NET Core API"]
    API --> Auth["AuthService"]
    API --> TenantSvc["TenantService"]
    API --> WorkspaceSvc["WorkspaceService"]
    Auth --> DB[("PostgreSQL")]
    TenantSvc --> DB
    WorkspaceSvc --> DB
    Auth --> Email["Resend / Development email preview"]
    API --> Rate["AuthRateLimitMiddleware"]
    Rate --> Redis[("Redis counters")]
    Rate -. "fallback" .-> Memory["In-process counters"]
~~~

## Code responsibilities

| Path | Responsibility |
|---|---|
| src/api/Program.cs | Dependency injection, JWT validation, middleware, routes |
| src/api/Models/ | Tenant, User, Workspace, RefreshToken, TenantInvitation, AuditEvent |
| src/api/Data/AppDbContext.cs | EF Core sets, indexes, and relationships |
| src/api/Migrations/ | Versioned database migration and model snapshot |
| src/api/Services/AuthService.cs | Registration, verification, login, refresh, reset, invitation acceptance |
| src/api/Services/TenantService.cs | Organization/member management, invitations, role changes, audit listing |
| src/api/Services/WorkspaceService.cs | Tenant-scoped workspace CRUD |
| src/api/Services/ResendEmailSender.cs | Resend delivery and Development preview links |
| src/api/Services/RedisRateLimitStore.cs | Redis counters with in-process fallback |
| src/api/Security/TenantContext.cs | Resolves tenant, user, and role from verified claims |
| src/web/src/App.tsx | Auth lifecycle and workspace/member dashboard |

## Identity lifecycle

Registration creates the tenant and first Owner user, hashes the password, and stores only a hash of a random email-verification token. Tokens expire after 24 hours. Unverified users cannot sign in.

Login issues a one-hour JWT and a 30-day opaque refresh token. Only the refresh-token hash is persisted. Refresh atomically revokes the submitted record before creating a replacement. Logout revokes the submitted refresh token. Password reset replaces the password hash and revokes all active refresh tokens. Existing access JWTs remain valid until their short expiry.

Password-reset requests return generic responses regardless of email existence. Reset links expire after one hour. Invitation tokens expire after seven days, are single-use, and verify the invited email upon acceptance.

## Tenant isolation and authorization

TenantContext reads tenant_id, subject, and role from the authenticated principal after JWT validation. Workspace detail and mutation queries include both workspace ID and current tenant ID. Organization/member/audit operations use the same tenant context. Tenant IDs supplied by clients are not authorization inputs.

- Owner/Admin can create, update, and delete workspaces.
- Owner/Admin can list members and invite teammates.
- Admin can invite Members only; Owner can invite Members or Admins.
- Only Owner can rename the organization, change roles, and remove members.
- Owner cannot be changed or removed through these routes.

Email uniqueness is global in this version. Invitation acceptance creates a new user rather than adding an existing email to another tenant.

## Data model

- Tenant: organization identifier, name, created timestamp.
- User: tenant, normalized email, full name, password hash, role, verification/reset token hashes and expiries, last login.
- Workspace: tenant ID, name, creation time; unique tenant/name index.
- RefreshToken: user ID, token hash, expiry, revocation timestamp, replacement token hash.
- TenantInvitation: tenant ID, email, role, token hash, expiry, acceptance timestamp.
- AuditEvent: tenant ID, actor, action, entity metadata, timestamp.

## Database lifecycle

The API applies EF Core migrations at startup using MigrateAsync. The initial PostgreSQL migration creates the new tables and adds columns needed to upgrade the original schema. It uses idempotent SQL so it can initialize a new database or move an earlier EnsureCreated database to the new schema.

Future schema changes should use migrations. Do not use EnsureCreated for schema evolution.

## Email delivery

IEmailSender abstracts delivery. ResendEmailSender posts messages to Resend when RESEND_API_KEY is set. EMAIL_FROM must be verified with the provider. In Development with no key, preview links are logged. Never expose preview-link logs in production.

## Distributed rate limiting

AuthRateLimitMiddleware protects auth routes. RedisRateLimitStore uses atomic Redis increments with expirations. If Redis is not configured or fails, it uses concurrent in-process counters. This fallback is for local/degraded operation and is not shared across multiple API replicas.

## Frontend session behavior

The frontend stores access and refresh tokens in sessionStorage. Authenticated requests include a Bearer token. On 401, the client attempts refresh and retries once. Sign-out revokes the refresh token and clears local session state. Verification/reset/invitation links are read from URL query parameters.

sessionStorage is accessible to same-origin JavaScript. A production release needs strong XSS prevention, a reviewed CSP, and a deliberate token-storage decision.

## Boundaries

Billing, subscriptions, payment processing, SSO, file storage, advanced analytics, production deployment automation, monitoring, and backup/restore orchestration are not implemented in this repository.
