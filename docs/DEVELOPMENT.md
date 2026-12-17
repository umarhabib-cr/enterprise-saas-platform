# Development Guide

## Toolchain

- .NET SDK 10.0.100 or a later feature-band accepted by global.json.
- Node.js 22 and npm.
- Docker Compose v2.
- PostgreSQL and Redis are provided by Compose; Redis can fall back to process-local rate-limit counters when unavailable.

## API build and tests

~~~bash
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet build src/api/EnterpriseSaaS.Api.csproj --configuration Release
dotnet test tests/api.tests/EnterpriseSaaS.Api.Tests.csproj --configuration Release
~~~

Tests cover workspace tenant isolation/CRUD behavior, account verification/invitation flows, verified-user SSO account matching, Stripe HMAC signatures, plan entitlements, and tenant-scoped analytics. PostgreSQL migration, HTTP authorization, and full webhook/database integration coverage should continue to expand.

## Frontend build and tests

~~~bash
cd src/web
npm install
npm run build
npm run test
~~~

The Vitest suite includes formatting helper tests. Add component and browser E2E coverage for user flows before production release.

## Migrations

The API applies EF Core migrations at startup with Database.MigrateAsync(). The first migration bridges the original portfolio schema; the next adds subscription, file metadata, and Stripe event receipt tables. Keep the model snapshot synchronized when generating future migrations. Review SQL before applying migrations to valuable databases.

## Development Compose

~~~bash
cp .env.example .env
docker compose config --quiet
docker compose up --build
~~~

The API health check requires a healthy PostgreSQL connection. File data and Data Protection keys are stored in named volumes.

## Production Compose

~~~bash
docker compose -f compose.production.yml config --quiet
docker compose -f compose.production.yml up --build -d
~~~

Supply production environment values first. The production stack builds a static Nginx frontend and an API image; TLS termination, public DNS, reverse proxy, firewall, backup, monitoring, and secret management remain outside Compose.

## GitHub Actions

The workflow runs:
- .NET restore, Release build, and API unit tests.
- Frontend production build and Vitest tests.
- Development and production Compose configuration checks.
- Docker API image build/start and /health smoke test.
- Frontend dashboard HTTP smoke test.

The workflow does not deploy to a public server because deployment requires your own host, DNS, TLS, and secret configuration.

## Security conventions

- Tenant scope comes from the authenticated server-side principal only.
- Never accept tenant IDs or Stripe Price IDs from request bodies as authorization/payment controls.
- Store password hashes, refresh-token hashes, and verification/reset/invite token hashes; never log raw tokens.
- Validate Stripe webhook signatures against the raw request payload.
- Keep Development email preview links disabled outside Development.
- Keep uploaded files under the tenant's storage root and serve them only through authorization.
- Persist Data Protection keys for stable OIDC cookies.
- Never disable EF migration warnings to hide a broken schema; review model snapshots and migration SQL.

## Before merging

Release build, API unit tests, frontend build/tests, Compose configuration, API runtime health, migrations, tenant isolation, and affected documentation should all pass.
