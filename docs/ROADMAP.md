# Current Scope and Roadmap

This page separates behavior that exists in the repository today from work that is planned. A capability should not be described as implemented until it is present in code and covered by appropriate verification.

## Implemented in the current codebase

| Capability | Current implementation |
|---|---|
| Organization registration | Creates a tenant and first user |
| Initial organization owner | First registered account receives `Owner` |
| Password storage | ASP.NET Core `PasswordHasher<User>` |
| Sign-in | Email/password login |
| Access token | Signed JWT with one-hour expiry |
| JWT validation | Issuer, audience, signature, and lifetime validation |
| Current identity | Authenticated `/api/v1/me` endpoint |
| Multi-tenant workspace listing | Query is filtered by tenant ID from validated JWT claims |
| Workspace creation | Owner/Admin authorization policy |
| Data persistence | PostgreSQL through EF Core |
| Responsive dashboard | Login, organization registration, status, workspace list/create, sign-out |
| Local container setup | API, frontend, PostgreSQL, and Redis Compose services |
| API documentation | Swagger UI in Development |
| CI workflow | API build/tests, frontend build, Compose syntax validation |

## Current limitations

The following items are not implemented and should not be presented as completed product features:

- Email verification and verification email delivery.
- Password reset and recovery email flow.
- Refresh-token issuance, rotation, storage, and revocation.
- Server-side session invalidation or token revocation on sign-out.
- Login rate limiting, account lockout, brute-force protection, and bot detection.
- User invitations, team/member management, and role assignment.
- Tenant administration, organization settings, or tenant switching.
- Workspace detail, update, and delete API endpoints.
- Billing, subscriptions, invoices, and payment provider integration.
- Audit logs and activity history.
- File uploads and object storage.
- Redis-backed caching, distributed sessions, queues, or rate limiting.
- EF Core migrations and an automated production migration process.
- Production deployment manifests, HTTPS termination, backups, monitoring, metrics, and alerting.

## Recommended implementation order

### Priority 1 — Complete core identity lifecycle
- Add refresh tokens with rotation and server-side revocation.
- Add email verification.
- Add forgot-password and password-reset flows.
- Add sign-in rate limiting and failed-login protections.
- Review token storage and browser security.

### Priority 2 — Complete tenant administration
- Add invitations and membership records.
- Add role assignment and authorization management.
- Add tenant profile/settings endpoints.
- Add workspace detail, update, and delete operations.
- Add consistent validation and conflict responses.

### Priority 3 — Production data and operations
- Add EF Core migrations and migration deployment steps.
- Integrate Redis intentionally, or remove it from the active stack until needed.
- Add structured logging, audit events, metrics, tracing, and alerting.
- Document backup and restore procedures.
- Add production HTTPS/reverse proxy and managed secret configuration.

### Priority 4 — SaaS business capabilities
- Add plan and subscription models.
- Integrate a payment provider.
- Add invoices, entitlements, and subscription lifecycle handling.
- Add usage tracking and tenant-level quotas.

### Priority 5 — Verification
- Add PostgreSQL-backed API integration tests.
- Add authorization and cross-tenant isolation tests at the HTTP layer.
- Add frontend unit/component tests.
- Add end-to-end browser tests for registration, sign-in, and workspace flows.
- Add container startup and health verification to CI.
- Perform dependency, security, and deployment reviews.

## Definition of production readiness

Do not mark the application production-ready solely because builds or unit tests pass. A production release should have, at minimum:
- Reviewed authentication and authorization flows.
- Automated protection against brute force and abuse.
- A safe schema migration strategy.
- HTTPS and managed secret storage.
- Backup and restore validation.
- Operational logging, monitoring, and incident visibility.
- Tenant isolation tests at service and HTTP/API layers.
- Documented deployment, rollback, and recovery procedures.
