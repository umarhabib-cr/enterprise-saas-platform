# Current Scope and Roadmap

## Implemented

- Organization registration, email verification, password reset and refresh-token lifecycle.
- JWT authentication, Owner/Admin/Member policies, tenant isolation, and rate limits.
- Tenant settings, member invitations/acceptance, role changes, removal, and audit history.
- Workspace detail/list/create/update/delete.
- Free/Starter/Professional plan definitions and API-enforced member/workspace/storage quotas.
- Stripe Checkout and Billing Portal integration with signed webhook validation and event receipt idempotency.
- Tenant usage analytics.
- Tenant-isolated local file upload/download/delete with extension allowlisting, binary signature checks, and SHA-256 metadata.
- Optional OIDC authorization-code SSO for existing verified users.
- PostgreSQL migrations and model snapshot.
- Resend transactional email integration.
- Development Compose and production Compose templates.
- API/frontend unit test commands and GitHub Actions build/runtime smoke checks.

## Provider configuration still required

Code for an integration does not connect an external account by itself. Supply valid credentials and provider setup for:
- Resend: API key and verified sender identity.
- Stripe: secret key, webhook signing secret, Starter/Pro Price IDs, and registered webhook events.
- OIDC: authority/issuer, client ID/secret, API callback registration, and pre-provisioned verified user accounts.

Until those settings are configured, corresponding external workflows remain unavailable. Stripe test mode should be used before live billing.

## Verification and production hardening still required

- PostgreSQL-backed integration tests for migrations, constraints, webhook transaction behavior, and storage persistence.
- Browser end-to-end tests for all account, workspace, membership, billing, SSO, analytics, and file flows.
- Multi-tenant authorization tests at the HTTP layer and an independent security review.
- Malware scanning and an S3-compatible storage adapter before exposing file uploads at scale.
- Backup/restore tests for PostgreSQL and file volumes.
- TLS ingress/reverse proxy, DNS, firewalls, secret rotation, monitoring, logs, metrics, tracing, and alerting.
- Load testing and Redis failover tests.
- Review of browser token hand-off/storage and a strict production content-security policy.

## Not implemented

- SAML, SCIM, and just-in-time SSO account provisioning.
- Payment tax calculation/custom invoice generation and marketplace billing workflows.
- Advanced analytics exports, custom dashboards, and scheduled reports.
- Organization ownership transfer and sole-Owner recovery.
- Multi-region deployment and automated managed-cloud infrastructure.

## Production checklist

Do not call the application production-ready solely because CI passes. Before a public launch:
- Configure provider credentials, callback URLs, sender identity, Stripe webhook events, and Price IDs.
- Run the production Compose stack behind a TLS reverse proxy.
- Store secrets in a managed secret system and rotate them.
- Use tested backups and restore procedures for PostgreSQL and uploaded files.
- Add malware scanning and object storage if files are public-facing or multi-node.
- Complete HTTP-level tenant isolation, auth, SSO, and webhook replay testing.
- Run browser E2E, load, dependency, and independent security reviews.
- Add monitoring, alerting, rollback, and incident procedures.
