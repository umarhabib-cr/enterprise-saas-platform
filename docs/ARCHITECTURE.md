# Architecture

## System topology

The browser is a React + TypeScript single-page application. ASP.NET Core 10 owns authentication, tenant scoping, entitlements, billing, file access, analytics, and persistence. PostgreSQL stores application records; Redis stores authentication rate-limit counters. Stripe, Resend, and an OIDC identity provider are optional external integrations.

~~~mermaid
flowchart TB
    Browser["React / TypeScript"] --> API["ASP.NET Core API"]
    API --> JWT["JWT + tenant context"]
    API --> Tenant["Tenant administration"]
    API --> Workspace["Workspace CRUD"]
    API --> Billing["Stripe subscription service"]
    API --> Analytics["Usage analytics"]
    API --> Files["File metadata + local volume"]
    JWT --> PG[("PostgreSQL")]
    Tenant --> PG
    Workspace --> PG
    Billing --> PG
    Analytics --> PG
    Files --> PG
    Files --> Disk[("Persistent file volume")]
    API --> Redis[("Redis rate-limit counters")]
    API --> Resend["Resend email"]
    API --> OIDC["OpenID Connect"]
    Billing --> Stripe["Stripe Checkout / webhooks"]
~~~

## Core code areas

| Location | Responsibility |
|---|---|
| src/api/Program.cs | Middleware, policies, routes, migration boot |
| src/api/Data/AppDbContext.cs | Entity sets, relationships, indexes |
| src/api/Migrations/ | PostgreSQL migrations and EF model snapshot |
| src/api/Models/ | Tenant, user, workspace, invitation, token, audit, subscription, files, Stripe receipts |
| src/api/Services/AuthService.cs | Password lifecycle, token rotation, invitation and verified OIDC sign-in |
| src/api/Services/TenantService.cs | Member and tenant administration |
| src/api/Services/WorkspaceService.cs | Tenant-scoped CRUD |
| src/api/Services/StripeBillingService.cs | Stripe Checkout, Portal, HMAC webhook validation, event idempotency |
| src/api/Services/EntitlementService.cs | Plan limits and subscription-state policy |
| src/api/Services/LocalFileStorageService.cs | Tenant file validation, persistent writes, downloads and deletes |
| src/api/Services/AnalyticsService.cs | Tenant usage aggregates |
| src/api/Services/RedisRateLimitStore.cs | Redis and local rate-limit counters |
| src/web/src/App.tsx | Account, workspace, member, billing, analytics and file UI |
| src/web/Dockerfile, src/web/nginx.conf | Static production frontend image |

## Tenant security

- JWT signature, issuer, audience, and lifetime are validated before the tenant context is used.
- Tenant ID is obtained from the token's tenant_id claim.
- Workspace/member/file/analytics/billing service queries receive the tenant ID from the server-side context.
- A tenant ID submitted by the browser is not accepted as an authorization control.
- Owner/Admin policies separate organization and workspace administration from Member-level access.
- File storage uses a tenant directory and random GUID-based storage names; file reads always query metadata with the current tenant ID.

## Identity and SSO

Password accounts use ASP.NET Core Identity PasswordHasher. Email verification, reset, invitation, and refresh tokens are random opaque values; their hashes are stored in PostgreSQL. JWT access tokens expire after one hour; refresh tokens expire after 30 days and rotate on use.

OIDC is enabled only when Authority, Client ID, and Client Secret are configured. The API uses authorization code flow with a short-lived HttpOnly correlation/sign-in cookie. The OIDC provider must return email_verified=true and the email must match an existing verified user. The resulting application JWT session is returned to the frontend through a URL fragment rather than a query string. In Production, the public /signin-oidc path is forwarded by Nginx to the internal API over the trusted Compose network. SSO does not currently perform just-in-time user creation, SAML, or SCIM provisioning.

## Billing and entitlements

The API creates Stripe Checkout sessions using server-configured Price IDs, not amounts submitted by the browser. Webhooks are validated using Stripe's timestamped HMAC signature and a five-minute tolerance. Webhook event IDs are persisted uniquely so retries are idempotent. Subscription status and plan metadata are synchronized into the tenant's Subscription record.

The EntitlementService grants paid limits only to active or trialing subscriptions. Other states fall back to Free limits. API checks are applied before creating workspaces, inviting members, or uploading files.

## File storage

File metadata is stored in PostgreSQL. File bytes are written to a tenant-specific directory under FILE_STORAGE_PATH with a random storage name. The API allowlists file extensions, checks signatures for binary formats, calculates SHA-256, and limits each upload to 10 MB. Files are downloaded through an authenticated tenant-scoped endpoint.

This local-volume implementation is a single-host storage adapter. It has no antivirus scanner and is not intended as a multi-node object-storage solution. Production expansion should add S3-compatible storage, malware scanning, retention rules, and quota monitoring.

## Analytics

The analytics endpoint scopes all counts and date series to the authenticated tenant. It reports membership, workspaces, pending invitations, file count/bytes, event volume, plan status, and daily workspace/member/file activity for a clamped 7–90 day window.

## Deployment

The development Compose file runs PostgreSQL, Redis, API, and Vite. compose.production.yml builds API and static Nginx frontend images, persists database/files/Data Protection keys, and avoids publishing PostgreSQL/Redis ports. A TLS ingress/reverse proxy, provider secrets, backups, monitoring, firewall rules, and host patching remain deployment responsibilities.

## Remaining boundaries

SAML/SCIM, JIT SSO provisioning, object storage, antivirus scanning, payment tax/invoice customizations, full E2E/penetration testing, and provider-specific deployment automation are outside the current repository scope.
