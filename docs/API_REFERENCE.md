# API Reference

Base API URL in Development: http://localhost:8080. JSON uses camelCase names. Protected endpoints require Authorization: Bearer ACCESS_TOKEN.

## Authentication and account lifecycle

### Register
POST /api/v1/auth/register

~~~json
{
  "tenantName": "Acme Studio",
  "fullName": "Alex Morgan",
  "email": "alex@example.com",
  "password": "a-long-local-password"
}
~~~

Creates a tenant and its first Owner. Password must contain at least 12 characters. Returns 202 and requires email verification. Email is normalized to lowercase and globally unique.

### Verify and resend
- POST /api/v1/auth/verify-email — body { "token": "..." }; email link expires after 24 hours and is single-use.
- POST /api/v1/auth/resend-verification — body { "email": "alex@example.com" }; response is generic to avoid account enumeration.

### Login, refresh, logout
- POST /api/v1/auth/login — body { "email": "...", "password": "..." }; verified email required.
- POST /api/v1/auth/refresh — body { "refreshToken": "..." }; rotates the 30-day refresh token.
- POST /api/v1/auth/logout — body { "refreshToken": "..." }; revokes the supplied refresh token.

Access JWTs expire after one hour. Refresh tokens are random opaque values stored as hashes. Reuse of an already rotated refresh token is rejected. Logout revokes the refresh token; the access JWT remains valid until its expiry.

### Password recovery
- POST /api/v1/auth/password/forgot — body { "email": "..." }; always returns a generic 202.
- POST /api/v1/auth/password/reset — body { "token": "...", "password": "new-password-12-plus" }; updates the password and revokes active refresh sessions.

### OIDC single sign-on
When all three OIDC settings are present:
- GET /api/v1/auth/sso/start — redirects to the configured identity provider using authorization code flow.
- Provider callback URI: /signin-oidc.
- GET /api/v1/auth/sso/callback — completes the application session and redirects to the web app with the short-lived app session encoded in the URL fragment.

The identity provider must return email_verified=true and that address must match an existing, verified application user. User/tenant provisioning remains an Owner invitation/registration operation; OIDC does not automatically create accounts. In Production, the registered callback is the public HTTPS path /signin-oidc, proxied to the internal API.

## Organization and members

All operations use the tenant ID from the validated JWT, not a client-supplied tenant ID.

- GET /api/v1/me — current identity.
- GET /api/v1/tenant — organization information.
- PATCH /api/v1/tenant — Owner only; body { "name": "New organization name" }.
- GET /api/v1/tenant/members — Owner/Admin.
- POST /api/v1/tenant/invitations — Owner/Admin; body { "email": "member@example.com", "role": "Member" }.
- PUT /api/v1/tenant/members/{memberId}/role — Owner only; body { "role": "Admin" }.
- DELETE /api/v1/tenant/members/{memberId} — Owner only; cannot remove the Owner or self.
- GET /api/v1/tenant/audit?take=30 — Owner/Admin; take is clamped to 1–100.

Admins may invite Members. Owners may invite Members or Admins. Invitation tokens expire after seven days and can be accepted once.

## Workspaces

All routes are tenant-scoped. Read routes require authentication; create/update/delete require Owner/Admin.

- GET /api/v1/workspaces
- GET /api/v1/workspaces/{id}
- POST /api/v1/workspaces body { "name": "Operations" }
- PUT /api/v1/workspaces/{id} body { "name": "Operations - EMEA" }
- DELETE /api/v1/workspaces/{id}

Names are limited to 120 characters and unique per tenant. Cross-tenant IDs are returned as not found.

## Plans and Stripe billing

### Plans
GET /api/v1/billing/plans

Returns the configured Free, Starter, and Professional plan definitions and their member/workspace/storage limits.

### Current subscription
GET /api/v1/tenant/billing

Returns the current plan key, subscription status, customer ID (when present), period end, and cancellation flag.

### Create Checkout session
POST /api/v1/tenant/billing/checkout — Owner only.

~~~json
{ "planKey": "starter" }
~~~

The API reads the Stripe Price ID from STRIPE_PRICE_STARTER or STRIPE_PRICE_PRO, creates a Stripe Checkout subscription session, and returns { "url": "..." }. It never trusts a browser-supplied amount or Price ID.

### Billing portal
POST /api/v1/tenant/billing/portal — Owner only. Returns the Stripe Billing Portal URL for an existing Stripe customer.

### Webhook
POST /api/v1/billing/webhook

Configure this URL in Stripe and send the raw request body plus the Stripe-Signature header. The API validates the HMAC signature and timestamp within five minutes, processes subscription lifecycle/payment events, and records event IDs to prevent duplicate processing.

Required environment settings: STRIPE_SECRET_KEY, STRIPE_WEBHOOK_SECRET, STRIPE_PRICE_STARTER, STRIPE_PRICE_PRO.

Subscribe to checkout.session.completed, customer.subscription.created, customer.subscription.updated, customer.subscription.deleted, invoice.payment_succeeded, and invoice.payment_failed.

Until valid secrets and Price IDs are supplied, paid checkout is intentionally unavailable. Stripe test mode should be used during development.

### Entitlements

- Free: 3 members, 3 workspaces, 100 MB.
- Starter: 20 members, 20 workspaces, 5 GB.
- Professional: 500 members, 1,000 workspaces, 100 GB.

Only active and trialing subscriptions receive paid plan entitlements. Other states fall back to Free limits. Limits are checked when adding workspaces/members and uploading files.

## Files

- GET /api/v1/files — list the current tenant's recent file metadata.
- POST /api/v1/files — multipart/form-data with one field named file.
- GET /api/v1/files/{id} — download; tenant-scoped.
- DELETE /api/v1/files/{id} — Owner/Admin; tenant-scoped.

Accepted extensions: PDF, PNG, JPG/JPEG, WEBP, TXT, CSV. Binary formats receive signature checks. Each file is limited to 10 MB. Files use a random storage name and SHA-256 metadata; original names are metadata only. Local files are stored under FILE_STORAGE_PATH (default storage).

The API does not currently scan files for malware. Public deployments should add malware scanning and a hardened object-storage service before accepting untrusted files at scale.

## Analytics

GET /api/v1/analytics/summary?days=30 — Owner/Admin. The requested period is clamped to 7–90 days. Returns members, workspaces, pending invitations, file count/storage bytes, audit event count, current plan/status, and daily usage totals.

## Health and rate limiting

- GET / — API information.
- GET /health — database connectivity health check.
- Auth endpoints are rate-limited by IP and route: up to 15 requests/minute for normal auth operations and 5/minute for password-related endpoints. Redis backs the counters when available; otherwise they are per-process.

Unexpected exceptions are returned as generic problem details without internal exception content. Common statuses are 400 validation/provider configuration, 401 authentication/signature failure, 403 role policy, 404 missing tenant-scoped resource, 409 uniqueness conflict, 429 rate limit, and 503 an unavailable/unconfigured Stripe webhook endpoint.
