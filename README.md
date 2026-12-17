# Enterprise SaaS Platform

[![CI](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml/badge.svg)](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4) ![React](https://img.shields.io/badge/React-19-149ECA) ![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1) ![Redis](https://img.shields.io/badge/Redis-7-DC382D)

A full-stack, multi-tenant SaaS workspace platform built with ASP.NET Core 10, C#, React 19, TypeScript, PostgreSQL, and Redis. It includes account lifecycle management, tenant administration, workspaces, usage analytics, plan entitlements, Stripe subscription billing, tenant-isolated file storage, optional OpenID Connect SSO, Docker environments, migrations, and CI.

The dashboard uses the Northstar product identity.

> **Project status:** The core SaaS application and integration points are implemented. Live payment processing, real transactional email, and SSO require provider credentials. The production Compose file is a single-host deployment template that should sit behind a TLS reverse proxy. It is not a managed cloud deployment or a security certification.

## Implemented capabilities

### Identity and access
- Organization registration and first Owner account.
- Password hashing with ASP.NET Core Identity PasswordHasher.
- Email verification, verification resend, password reset, and invitation acceptance.
- One-hour JWT access tokens and 30-day refresh tokens stored as hashes.
- Refresh-token rotation, reuse rejection, logout revocation, and session revocation after password reset.
- Role-based Owner/Admin/Member authorization.
- Optional OIDC authorization-code SSO for existing, verified accounts provisioned in the tenant.
- Authentication rate limits using Redis counters with a per-process fallback.

### Organization and collaboration
- Tenant-scoped organization settings, members, invitations, and activity history.
- Owner-managed member roles and removal.
- Workspace create, detail, update, and delete.
- Server-side tenant filtering derived from validated JWT claims.
- Audit events for account, tenant, workspace, file, and billing changes.

### SaaS monetization and usage
- Free, Starter, and Professional plan definitions.
- Per-plan member, workspace, and storage limits enforced by the API.
- Stripe Checkout session creation and customer billing portal.
- Stripe webhook signature verification, timestamp tolerance, event idempotency, and subscription status synchronization.
- Tenant usage analytics for members, workspaces, pending invitations, files, storage, audit events, and daily activity.

### File management
- Tenant-isolated local file storage with metadata in PostgreSQL.
- PDF, PNG, JPG, WEBP, TXT, and CSV allowlist.
- Content signature checks for binary formats, random storage names, SHA-256 metadata, and a 10 MB per-file limit.
- Authorized download and Owner/Admin deletion.

### Operations and developer experience
- EF Core migrations and migration snapshot.
- Development Compose stack: PostgreSQL, Redis, API, and Vite.
- Production Compose template: PostgreSQL, Redis, API, persistent storage, and Nginx static frontend.
- API health check, Development Swagger, production security headers, and persistent ASP.NET Data Protection keys.
- GitHub Actions API build/tests, frontend build/unit tests, Compose configuration validation, and container startup health smoke test.

## Technology stack

| Layer | Technology |
|---|---|
| API | C#, ASP.NET Core 10 Minimal APIs |
| Identity | JWT Bearer, ASP.NET Core PasswordHasher, OpenID Connect |
| Data access | Entity Framework Core 10, Npgsql |
| Database | PostgreSQL 17 |
| Frontend | React 19, TypeScript 5.8, Vite 6 |
| Rate limiting | Redis 7, in-process fallback |
| Billing | Stripe Checkout, Billing Portal, signed webhooks |
| Email | Resend HTTP API |
| Files | Tenant-scoped local persistent volume |
| Containers | Docker, Docker Compose, Nginx |
| CI | GitHub Actions |

## Architecture

~~~mermaid
flowchart TB
    Browser["React + TypeScript"] --> API["ASP.NET Core API"]
    API --> Auth["Identity / OIDC"]
    API --> Tenant["Tenant administration"]
    API --> Workspace["Workspace service"]
    API --> Billing["Stripe billing service"]
    API --> Files["Tenant file storage"]
    API --> Analytics["Usage analytics"]
    Auth --> PG[("PostgreSQL")]
    Tenant --> PG
    Workspace --> PG
    Billing --> PG
    Files --> PG
    Files --> Volume[("File volume")]
    API --> Redis[("Redis rate limits")]
    Auth --> Email["Resend email"]
    Billing --> Stripe["Stripe"]
    Auth --> IdentityProvider["OIDC provider"]
~~~

## Development setup

### Requirements
- Git.
- Docker Desktop or Docker Engine with Docker Compose v2.

Clone the repository:

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

Create the local environment file:

**Windows PowerShell**
~~~powershell
Copy-Item .env.example .env
notepad .env
~~~

**macOS / Linux**
~~~bash
cp .env.example .env
nano .env
~~~

Generate a strong JWT secret:

~~~bash
openssl rand -hex 32
~~~

Set POSTGRES_PASSWORD and JWT_SIGNING_KEY in .env, then start the application:

~~~bash
docker compose up --build
~~~

Open:
- Dashboard: http://localhost:5173
- API: http://localhost:8080
- API health: http://localhost:8080/health
- Swagger (Development only): http://localhost:8080/swagger

The API applies EF Core migrations at startup. Development email links are printed in API logs when no Resend key is configured:

~~~bash
docker compose logs -f api
~~~

### First use
1. Register an organization and its Owner account.
2. Open the email verification preview link in the API logs, or the delivered email if Resend is configured.
3. Sign in.
4. Create workspaces, invite teammates, and review analytics.
5. Upload a supported file to the tenant file library.
6. Use the Free plan limits, or configure Stripe to enable paid checkout and subscription management.

## Optional integrations

### Resend
Set RESEND_API_KEY and a verified EMAIL_FROM. Without a key, Development logs preview links. Non-Development deployments require a configured sender.

### Stripe
Configure STRIPE_SECRET_KEY, STRIPE_WEBHOOK_SECRET, STRIPE_PRICE_STARTER, STRIPE_PRICE_PRO, PUBLIC_WEB_URL, and optionally BILLING_SUCCESS_URL / BILLING_CANCEL_URL.

Register a webhook at /api/v1/billing/webhook. Subscribe to Checkout session completion, customer subscription created/updated/deleted, and invoice payment succeeded/failed events. Use Stripe test mode while developing. Live checkout will not work until valid Price IDs and secrets are supplied.

### OpenID Connect SSO
Set OIDC_AUTHORITY, OIDC_CLIENT_ID, and OIDC_CLIENT_SECRET, then set VITE_SSO_ENABLED=true. Register the API callback URI /signin-oidc with the identity provider. SSO signs in an existing, verified application account by email; it does not auto-provision users or implement SCIM.

## Production Compose template

compose.production.yml builds the API and static Nginx frontend, keeps PostgreSQL and Redis on the internal Compose network, and persists database, file, and ASP.NET Data Protection data.

Set production values for POSTGRES_PASSWORD, JWT_SIGNING_KEY, WEB_ORIGIN, PUBLIC_WEB_URL, PUBLIC_API_URL, RESEND_API_KEY, and EMAIL_FROM. Then run:

~~~bash
docker compose -f compose.production.yml config --quiet
docker compose -f compose.production.yml up --build -d
~~~

The web port is bound to 127.0.0.1 for a host TLS reverse proxy. Forward `Host`, `X-Forwarded-For`, and `X-Forwarded-Proto: https`; Nginx proxies API routes to the internal API service. Configure HTTPS, DNS, backups, monitoring, firewall rules, and secrets outside this Compose file. The local file volume is for a single application host; use a reviewed object-storage adapter and malware scanning before a multi-node or public upload service.

## API overview

| Method | Route | Access | Purpose |
|---|---|---|---|
| POST | /api/v1/auth/register | Public | Register organization and Owner |
| POST | /api/v1/auth/verify-email | Public | Verify email |
| POST | /api/v1/auth/login | Public | Password sign-in |
| POST | /api/v1/auth/refresh | Refresh token | Rotate refresh token |
| POST | /api/v1/auth/logout | Refresh token | Revoke refresh token |
| POST | /api/v1/auth/password/forgot | Public | Request reset |
| POST | /api/v1/auth/password/reset | Public | Reset password |
| GET | /api/v1/auth/sso/start | OIDC configured | Start SSO |
| GET | /api/v1/auth/sso/callback | OIDC cookie | Complete SSO |
| GET/POST/PUT/DELETE | /api/v1/workspaces | Authenticated / Owner/Admin writes | Workspace CRUD |
| GET/PATCH | /api/v1/tenant | Authenticated / Owner update | Organization details |
| GET/POST/PUT/DELETE | /api/v1/tenant/members | Owner/Admin / Owner writes | Membership |
| GET | /api/v1/tenant/audit | Owner/Admin | Audit history |
| GET | /api/v1/analytics/summary | Owner/Admin | Usage analytics |
| GET/POST | /api/v1/files | Authenticated | List/upload files |
| GET/DELETE | /api/v1/files/{id} | Authenticated / Owner/Admin delete | Download/delete file |
| GET | /api/v1/billing/plans | Public | Plan definitions |
| GET/POST | /api/v1/tenant/billing | Authenticated / Owner writes | Billing overview/checkout/portal |
| POST | /api/v1/billing/webhook | Stripe signature | Subscription events |
| GET | /health | Public | Database/API health |

See API Reference for request details.

## Known deployment boundaries

- Stripe, Resend, and OIDC need real provider configuration and verified callback/domain settings.
- SSO is OIDC login for pre-provisioned verified users; no SAML, SCIM, or JIT tenant provisioning.
- Files use a local persistent Docker volume; no S3-compatible object storage or antivirus scanner is included.
- Plan pricing is defined by Stripe Price IDs supplied through configuration.
- The production Compose template expects an external TLS ingress and operational controls.
- Full production-grade PostgreSQL integration tests, browser E2E tests, load testing, and an independent security review remain necessary.

See Roadmap for verification and future milestones.

## License

MIT — see LICENSE.
