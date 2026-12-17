# Enterprise SaaS Platform

A multi-tenant SaaS application built with ASP.NET Core 10 / C#, React + TypeScript, PostgreSQL and Redis.

## Features
- Organization registration and first Owner account creation
- Email/password sign-in using ASP.NET Core PasswordHasher
- Signed, one-hour JWT access tokens with issuer/audience/signature validation
- Tenant ID derived from the verified JWT claim, never from an untrusted request field
- Tenant-isolated workspace listing and creation
- Owner/Admin authorization policy
- React dashboard with registration, login, workspace listing and creation
- PostgreSQL persistence, Redis service, Docker Compose and GitHub Actions CI

## Local setup
1. Copy `.env.example` to `.env`.
2. Change `POSTGRES_PASSWORD` and `JWT_SIGNING_KEY` to unique local secrets. The JWT key must be at least 32 bytes.
3. Run `docker compose up --build`.
4. Open the dashboard at http://localhost:5173. API Swagger is available at http://localhost:8080/swagger in Development.

The development API creates its schema on startup. Before production use, replace this convenience with checked-in EF Core migrations and a controlled migration process.

## API endpoints
- `POST /api/v1/auth/register` — { tenantName, fullName, email, password }; password minimum 12 characters.
- `POST /api/v1/auth/login` — { email, password }.
- `GET /api/v1/me` — authenticated identity and tenant.
- `GET /api/v1/workspaces` — authenticated, tenant-scoped list.
- `POST /api/v1/workspaces` — Owner/Admin only.

## Structure
- `src/api` — ASP.NET Core API, EF Core models and services.
- `src/web` — React + TypeScript application.
- `tests/api.tests` — API service tests.
- `docker-compose.yml` — local PostgreSQL, Redis, API and frontend.

## Security and production hardening
Passwords are hashed, tokens are short-lived, and tenant scope is taken from validated claims. This is a portfolio project and not a claim of production certification. Before production deployment add HTTPS enforcement, rate limiting, email verification, refresh-token rotation/revocation, password reset, audit logs, managed secrets, backups, database migrations, monitoring and security review. Redis is provisioned as an infrastructure dependency; cache/rate-limit integration is a follow-up task.
