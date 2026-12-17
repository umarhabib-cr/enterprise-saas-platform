# Development Guide

## Toolchain

- .NET SDK 10.0.100 or a later feature-band accepted by global.json.
- Node.js 22 and npm.
- PostgreSQL; Redis is optional for local work.
- Docker Compose v2 for container workflows.

## API build and tests

From the repository root:

~~~bash
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet build src/api/EnterpriseSaaS.Api.csproj --configuration Release
dotnet test tests/api.tests/EnterpriseSaaS.Api.Tests.csproj --configuration Release
~~~

Current unit tests cover tenant-scoped workspace listing, missing tenant context, tenant assignment during creation, cross-tenant detail isolation, update behavior, and cross-tenant delete protection.

Additional tests are still needed for auth token lifecycle, invitation expiry/reuse, every role boundary, rate limits, and PostgreSQL migration behavior.

## Frontend

~~~bash
cd src/web
npm install
npm run build
~~~

The build runs TypeScript compilation and Vite production bundling. Browser/component test coverage still needs to be added.

## Migrations

The API applies migrations on startup. The initial migration creates tenants, users, workspaces, refresh tokens, invitations, and audit events, and adds verification/reset/last-login columns to users. It supports a clean database and the earlier portfolio schema. New schema changes should be committed as EF migrations with an updated model snapshot. Review generated SQL before applying to valuable databases.

## Docker Compose

~~~bash
cp .env.example .env
docker compose config --quiet
docker compose up --build
~~~

See the Setup Guide for environment variables and optional Resend/Redis configuration.

## GitHub Actions

The current workflow runs:
- API restore, Release build, and .NET unit tests.
- Frontend dependency installation and production build.
- Compose validation, container build/start, and API health smoke test.

The container smoke test verifies migration/startup at the API health endpoint. It is not a complete browser end-to-end suite.

## Security conventions

- Tenant scope comes from the authenticated server-side principal only.
- Never accept tenant IDs from request payloads as authorization input.
- Store password hashes and hashed opaque tokens, not raw credentials/tokens.
- Never log passwords, JWTs, refresh tokens, API keys, or connection strings.
- Keep Development preview-link logging disabled outside Development.
- Use EF migrations; do not bypass them with EnsureCreated.
- Add tests for Owner/member invariants and tenant isolation.

## Before merging

Release build, API tests, frontend build, Compose health, role policy, cross-tenant behavior, and all affected documentation must be checked.
