# Current Scope and Roadmap

## Implemented

- Organization registration and first Owner account.
- Password hashing and email verification.
- Resend-verification flow and verified-email sign-in.
- JWT access tokens and hashed 30-day refresh tokens with rotation/revocation.
- Password-reset flow that revokes active refresh sessions.
- Authentication rate limiting using Redis when available and a local fallback.
- Tenant-scoped workspace list/detail/create/update/delete.
- Organization name settings.
- Member list, invitations, acceptance, role change, and removal.
- Tenant-scoped audit history.
- EF Core migration for new schema and upgrade from the original portfolio schema.
- Resend transactional email integration with Development link previews.
- Dashboard screens for authentication, workspaces, members, settings, and activity.
- Docker Compose configuration and GitHub Actions build/test pipeline.

## Verification still required

CI/build success is not a security certification. Remaining verification includes:
- PostgreSQL-backed API integration tests for migration compatibility, constraints, and concurrency.
- HTTP-level role/authorization tests for all protected routes.
- Auth lifecycle tests for expired/reused tokens and invitation reuse.
- Browser end-to-end tests for registration, verify, login, reset, invitation, and workspace management.
- Redis failover/load tests and multi-instance behavior verification.
- XSS/CSP/token-storage review, rate-limit bypass review, and independent security review.
- Backup/restore, rollback, and deployment exercises.

## Not implemented product modules

These capabilities are separate follow-up work and must not be described as present:
- Billing, subscription plans, invoices, payment gateway integration, renewals, and usage entitlements.
- SSO/SAML/OIDC enterprise identity providers.
- File uploads, object storage, and malware scanning.
- Advanced analytics, exports, and usage metering.
- Owner transfer and recovery when the sole Owner loses access.
- Production deployment manifests, TLS/reverse proxy, WAF, secret manager, metrics, tracing, alerting, and automated backups.

## Recommended next milestones

1. Complete PostgreSQL integration and browser E2E tests.
2. Perform application security review and harden browser token storage.
3. Add billing/subscriptions against a selected payment provider.
4. Add SSO and enterprise identity controls.
5. Add production deployment, backup, monitoring, and recovery automation.

## Production readiness

Do not mark the application production-ready solely because CI passes. Require provider-configured email, HTTPS, managed secrets, reliable Redis, tested database backup/restore, logs/metrics/tracing/alerting, comprehensive tenant-isolation tests, browser security controls, a rollback plan, and an independent review.
