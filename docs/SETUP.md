# Setup Guide

This project provides a Development Compose stack and a separate production-oriented Compose template. Use Development locally; use Production only after configuring real secrets, provider credentials, and a TLS reverse proxy.

## 1. Requirements

For Docker, install Git and Docker Desktop or Docker Engine plus Docker Compose v2. The Development stack includes PostgreSQL, Redis, ASP.NET Core API, and Vite frontend.

For manual development, install .NET SDK 10.0.100 (or an allowed later feature-band), Node.js 22, PostgreSQL 17, and optionally Redis.

## 2. Clone and configure

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

Copy .env.example to .env.

**Windows PowerShell**
~~~powershell
Copy-Item .env.example .env
notepad .env
~~~

**macOS/Linux**
~~~bash
cp .env.example .env
nano .env
~~~

Set a unique local POSTGRES_PASSWORD and a strong JWT_SIGNING_KEY of at least 32 UTF-8 bytes. Generate a local key with:

~~~bash
openssl rand -hex 32
~~~

The root .env is ignored by Git. Never commit real credentials.

## 3. Development stack

Start from the repository root:

~~~bash
docker compose config --quiet
docker compose up --build
~~~

Open:
- Dashboard: http://localhost:5173
- API: http://localhost:8080
- API health: http://localhost:8080/health
- Swagger: http://localhost:8080/swagger (Development only)

The API waits for healthy PostgreSQL and Redis containers and applies EF Core migrations at startup. The API health endpoint checks database connectivity.

### Create and verify the first organization

1. Select **Create one** on the sign-in page.
2. Enter organization name, full name, email, and a password of at least 12 characters.
3. Submit registration.
4. With no Resend key configured, open a second terminal and run:

~~~bash
docker compose logs -f api
~~~

5. Find the local email preview URL and open it to verify the address.
6. Return to the dashboard and sign in.

Without a Resend API key, Development logs preview links for verification, reset, and invitations. This preview mechanism must never be exposed in a public deployment.

### Dashboard features

- Workspaces: create, edit, delete, and list tenant workspaces.
- Members: invite teammates and manage their allowed roles.
- Organization: Owner can rename the tenant.
- Analytics: member/workspace/file usage and recent activity.
- Files: upload/download/delete tenant-isolated files (PDF, PNG, JPG, WEBP, TXT, CSV; up to 10 MB each).
- Billing: view Free/Starter/Professional plans; paid checkout requires Stripe credentials.
- Security: verified email login, password recovery, access-token refresh, and sign-out revocation.

### Optional Development integrations

**Resend:** set RESEND_API_KEY and EMAIL_FROM to an identity verified with Resend. When absent, Development logs preview links.

**Stripe:** set STRIPE_SECRET_KEY, STRIPE_WEBHOOK_SECRET, STRIPE_PRICE_STARTER, and STRIPE_PRICE_PRO. Add the webhook endpoint http://localhost:8080/api/v1/billing/webhook in Stripe test mode and subscribe to:
- checkout.session.completed
- customer.subscription.created
- customer.subscription.updated
- customer.subscription.deleted
- invoice.payment_succeeded
- invoice.payment_failed

**OpenID Connect:** set OIDC_AUTHORITY, OIDC_CLIENT_ID, and OIDC_CLIENT_SECRET, and set VITE_SSO_ENABLED=true. For a production deployment, register the public HTTPS callback URI https://app.example.com/signin-oidc with the provider. SSO cookies require HTTPS. The application only signs in existing users whose identity provider returns email_verified=true.

## 4. Production Compose template

compose.production.yml builds the API image and a static Nginx frontend. The API is not published directly to the host: the Nginx container proxies /api/, /health, and /signin-oidc to the internal API service. PostgreSQL and Redis remain internal-only. Database, file data, and ASP.NET Data Protection keys use persistent Docker volumes.

### Required production values

Set all of the following in .env before running Production:

| Variable | Purpose |
|---|---|
| POSTGRES_PASSWORD | Strong database password |
| JWT_SIGNING_KEY | Random secret, at least 32 bytes |
| WEB_ORIGIN | Public frontend origin, e.g. https://app.example.com |
| PUBLIC_WEB_URL | Public frontend base URL, e.g. https://app.example.com |
| RESEND_API_KEY | Resend API key for real transactional email |
| EMAIL_FROM | Sender identity verified with Resend |
| WEB_PORT | Host port for Nginx (default 8081) |

Optional integrations:
- Stripe: STRIPE_SECRET_KEY, STRIPE_WEBHOOK_SECRET, STRIPE_PRICE_STARTER, STRIPE_PRICE_PRO.
- OIDC: OIDC_AUTHORITY, OIDC_CLIENT_ID, OIDC_CLIENT_SECRET, and VITE_SSO_ENABLED=true.
- Stripe redirect overrides: BILLING_SUCCESS_URL and BILLING_CANCEL_URL.

Set WEB_ORIGIN and PUBLIC_WEB_URL to your actual HTTPS site. Do not leave the Development localhost values for a public deployment.

### Build and start

~~~bash
docker compose -f compose.production.yml config --quiet
docker compose -f compose.production.yml build
docker compose -f compose.production.yml up -d
docker compose -f compose.production.yml ps
~~~

The Nginx container is bound to 127.0.0.1:8081 by default, so a host TLS reverse proxy can reach it without exposing the plain-HTTP port publicly. Put a TLS reverse proxy/load balancer in front of it and forward the original Host, X-Forwarded-For, and X-Forwarded-Proto: https headers. The Nginx API proxy passes those headers to ASP.NET Core so OIDC callback URLs and secure cookies use the public HTTPS scheme. Do not publish the API port or PostgreSQL/Redis ports directly to the public internet.

Configure DNS, TLS certificates, firewall restrictions, secret storage/rotation, database backups, file-volume backups, monitoring, alerting, and rollback procedures outside this Compose file. The file service uses a single-host persistent volume; a multi-node deployment should replace it with reviewed object storage and malware scanning.

### Stripe webhook endpoint

For a public environment, register:

https://app.example.com/api/v1/billing/webhook

Use the actual public hostname. Stripe webhooks require the exact signing secret in STRIPE_WEBHOOK_SECRET. Checkout stays unavailable until valid Stripe secret and Price IDs are configured.

## 5. Manual development without Compose

Create a PostgreSQL database/user:

~~~sql
CREATE USER saas_app WITH PASSWORD 'replace-with-local-password';
CREATE DATABASE saas_platform OWNER saas_app;
~~~

Set environment variables before launching the API. PowerShell:

~~~powershell
$env:ConnectionStrings__Database = "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=replace-with-local-password"
$env:JWT_SIGNING_KEY = "paste-generated-secret-of-at-least-32-bytes"
$env:JWT_ISSUER = "EnterpriseSaaS"
$env:JWT_AUDIENCE = "EnterpriseSaaS.Web"
$env:WEB_ORIGIN = "http://localhost:5173"
$env:PUBLIC_WEB_URL = "http://localhost:5173"
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:REDIS_CONNECTION = "localhost:6379"
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet run --project src/api/EnterpriseSaaS.Api.csproj
~~~

Run the frontend in a second terminal:

~~~powershell
Set-Location src/web
$env:VITE_API_URL = "http://localhost:8080"
npm install
npm run dev
~~~

Open http://localhost:5173. When Redis is not available, API rate limiting uses an in-process fallback.

## 6. Tests and builds

From the repository root:

~~~bash
dotnet build src/api/EnterpriseSaaS.Api.csproj --configuration Release
dotnet test tests/api.tests/EnterpriseSaaS.Api.Tests.csproj --configuration Release
cd src/web
npm install
npm run build
npm run test
~~~

## 7. Stop and remove local data

Stop Development:

~~~bash
docker compose down
~~~

This preserves named volumes. To permanently delete local PostgreSQL, Redis, file, and Data Protection data:

~~~bash
docker compose down -v
~~~

Do not use -v when you need to retain local data.

## 8. Troubleshooting

**JWT key too short:** generate a value using openssl rand -hex 32.

**PostgreSQL/API health fails:** check docker compose ps, docker compose logs postgres, and docker compose logs api. The API waits for PostgreSQL and runs migrations at startup.

**Email not delivered locally:** without Resend, use the preview URL printed in API logs. Public Production requires Resend configuration.

**Stripe checkout unavailable:** configure a secret key, webhook secret, and Price IDs. Use test mode first.

**OIDC fails behind a proxy:** ensure the provider callback is registered as /signin-oidc on the public hostname and the ingress forwards X-Forwarded-Proto: https.

**Uploaded file disappears after container recreation:** ensure the file_data named volume is mounted. Back up this volume alongside PostgreSQL.

## 9. Production readiness

The Production Compose file is a deployment template, not a managed deployment. Complete backups/restore drills, HTTP-level tenant-isolation tests, browser E2E, malware scanning, TLS ingress, monitoring, secret management, load testing, and an independent security review before public launch.
