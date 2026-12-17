# Enterprise SaaS Platform

A production-oriented, multi-tenant SaaS starter built with **ASP.NET Core 10**, **C#**, **React**, **TypeScript**, **PostgreSQL**, and **Redis**.

## Architecture

- **API** — ASP.NET Core Web API, JWT authentication, tenant-scoped data access, role-based authorization, health endpoints.
- **Web** — React + TypeScript + Vite dashboard.
- **Database** — PostgreSQL with EF Core migrations.
- **Cache** — Redis for distributed caching and rate-limit storage (extension point).
- **Local infrastructure** — Docker Compose.

## Repository layout

```
src/
  api/                 ASP.NET Core API
  web/                 React + TypeScript frontend
tests/
  api.tests/           API/domain tests
docker-compose.yml
Dockerfile
```

## Prerequisites

- .NET 10 SDK
- Node.js 22+
- Docker Desktop / Docker Engine

## Quick start with Docker

1. Copy `.env.example` to `.env` and replace the development secrets.
2. Run:

```bash
docker compose up --build
```

3. API health: http://localhost:8080/health
4. Web dashboard: http://localhost:5173

The Compose file is intended for local development. Do not expose its development credentials to the public internet.

## Run without Docker

API:

```bash
cd src/api
dotnet restore
dotnet run
```

Web:

```bash
cd src/web
npm install
npm run dev
```

## Configuration

See `.env.example`. The API requires a PostgreSQL connection string and a sufficiently long JWT signing key. In production, inject secrets through a secret manager or deployment environment; never commit real credentials.

## Multi-tenancy and security

- Tenant identity is taken from a validated claim, not trusted from arbitrary request headers.
- Application data queries must always be tenant-scoped.
- Administrative endpoints require explicit authorization policies.
- JWT signing keys are configuration-driven and validated at startup.
- CORS origins are explicit configuration, not wildcarded in production.

## Development status

This repository is the implementation workspace. CI builds and tests the API and frontend on every push and pull request. Features are added incrementally and are not considered production-ready until CI and deployment verification pass.

## License

MIT
