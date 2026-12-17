# Development Guide

This document covers the normal developer workflow, local build/test commands, repository conventions, and the current GitHub Actions pipeline.

## Toolchain

- .NET SDK 10.0.100 or a later feature-band SDK accepted by `global.json`.
- Node.js 22 with npm.
- PostgreSQL for a manually hosted API, or Docker Compose for the full local stack.
- Git.
- Docker Desktop / Docker Engine with Compose v2 when using containers.

## Restore and build the API

From the repository root:

~~~bash
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet build src/api/EnterpriseSaaS.Api.csproj --configuration Release
~~~

The shared `Directory.Build.props` enables nullable reference types, implicit usings, latest analysis level, and warnings-as-errors.

## Run API tests

~~~bash
dotnet test tests/api.tests/EnterpriseSaaS.Api.Tests.csproj --configuration Release
~~~

The current tests exercise `WorkspaceService` behavior with EF Core's InMemory provider:
- Listing workspaces returns only the active tenant's workspaces.
- A missing tenant context returns an empty list.
- Creating a workspace without a tenant context is rejected.
- New workspaces are assigned to the active tenant.

These are service-level unit tests. They are not a replacement for PostgreSQL-backed API integration tests or full browser tests.

## Build the frontend

~~~bash
cd src/web
npm install
npm run build
~~~

The Vite build runs TypeScript project compilation before producing the production frontend bundle.

A Vitest test script is declared in `package.json`, but there are no frontend test files in the current tracked source tree and the current CI workflow does not execute `npm test`. Add meaningful frontend tests before making claims about frontend test coverage.

## Run a local Docker stack

From the repository root:

~~~bash
docker compose up --build
~~~

Use the [Setup Guide](SETUP.md) for environment configuration, URLs, shutdown, and troubleshooting.

## CI pipeline

Workflow file: `.github/workflows/ci.yml`

The workflow runs on pushes to `main`/`master`, pull requests, and manual dispatch.

| Job | Current checks |
|---|---|
| `api` | Set up .NET 10, restore API dependencies, build Release, run API test project |
| `web` | Set up Node 22, run `npm install`, run `npm run build` |
| `compose` | Copy `.env.example` to `.env`, validate Compose syntax with `docker compose config --quiet` |

Important: the Compose job validates configuration only. It does not start PostgreSQL, Redis, the API, or the frontend. The current pipeline does not run Docker-based end-to-end tests or deploy the application.

## Suggested contribution workflow

1. Create a feature branch from `main`.
2. Keep changes focused and follow the existing folder responsibilities.
3. Add or update tests for behavior changes.
4. Run the API tests and frontend build locally.
5. Run `docker compose config` after changing Compose/environment configuration.
6. Update README or relevant docs when behavior, configuration, or endpoints change.
7. Open a pull request describing the change and the checks performed.

## Code and documentation conventions

- Keep tenant resolution on the server side; never trust a client-supplied tenant ID for access control.
- Keep API request validation explicit.
- Do not log passwords, bearer tokens, signing keys, or connection strings.
- Keep secret values out of source control; update `.env.example` only with safe placeholders.
- Document whether a capability is implemented, partial, or planned.
- Prefer EF Core migrations for future schema evolution; do not add production reliance on `EnsureCreated`.

## Before merging a feature

- Confirm the change builds in Release.
- Add tests for normal, invalid, and unauthorized scenarios.
- Check tenant isolation, including attempts to access another tenant's records.
- Update API reference and setup documentation if public behavior/configuration changed.
- Ensure the CI workflow covers the new behavior where practical.
