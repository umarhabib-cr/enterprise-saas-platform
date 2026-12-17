# Enterprise SaaS Platform

[![CI](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml/badge.svg)](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4) ![React](https://img.shields.io/badge/React-19-149ECA) ![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1)

A full-stack, multi-tenant SaaS workspace platform built with ASP.NET Core 10, C#, React 19, TypeScript, PostgreSQL, and Redis. It includes organization onboarding, email verification, password recovery, rotating refresh tokens, tenant-scoped member and workspace administration, audit history, rate limiting, and a responsive dashboard.

> **Status:** Core SaaS workflows are implemented. Production operation still requires provider credentials, deployment controls, expanded integration/end-to-end testing, and the hardening listed in the roadmap.

## What it does

An organization can register and verify its first Owner account, sign in, manage workspaces, invite teammates, and review activity. The API derives tenant context from verified JWT claims and scopes organization/member/workspace operations to that tenant.

## Features

- Organization registration and first Owner account.
- ASP.NET Core password hashing and email verification.
- Resend-verification and password-reset flows with hashed, expiring, single-use tokens.
- One-hour JWT access tokens and 30-day hashed refresh tokens with rotation and logout revocation.
- Password reset revokes active refresh sessions.
- Redis-backed authentication rate-limit counters with an in-process fallback.
- Tenant-scoped organization settings, member listing, invitations, roles, and removal.
- Tenant-scoped workspace list/detail/create/update/delete.
- Tenant audit history.
- Responsive React dashboard with auth lifecycle and admin screens.
- PostgreSQL persistence and EF Core migration.
- Docker Compose stack for PostgreSQL, Redis, API, and frontend.
- Swagger in Development and a database health endpoint.

## Technology stack

| Layer | Technology |
|---|---|
| API | C#, ASP.NET Core 10 Minimal APIs |
| Authentication | JWT Bearer, ASP.NET Core PasswordHasher |
| Persistence | Entity Framework Core 10, Npgsql |
| Database | PostgreSQL 17 |
| Frontend | React 19, TypeScript 5.8, Vite 6 |
| Rate limiting | Redis 7 with in-process fallback |
| Email | Resend HTTP API (optional provider configuration) |
| Containers / CI | Docker Compose, GitHub Actions |

## Architecture

~~~mermaid
flowchart LR
    Browser["React + TypeScript dashboard"] -->|"JSON + JWT"| API["ASP.NET Core API"]
    API --> Auth["AuthService"]
    API --> Tenant["TenantService"]
    API --> Workspace["WorkspaceService"]
    Auth --> Email["Resend / Development preview"]
    Auth --> DB[("PostgreSQL")]
    Tenant --> DB
    Workspace --> DB
    API --> Redis[("Redis rate-limit counters")]
~~~

## Quick start

Requirements: Git and Docker Desktop (or Docker Engine with Compose v2).

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

Create the environment file.

**Windows PowerShell**
~~~powershell
Copy-Item .env.example .env
notepad .env
~~~

**macOS / Linux**
~~~bash
cp .env.example .env
nano .env
~~~

Set a unique PostgreSQL password and generate a JWT key:

~~~bash
openssl rand -hex 32
~~~

Put the generated value in JWT_SIGNING_KEY inside .env, then start:

~~~bash
docker compose up --build
~~~

Open the dashboard at http://localhost:5173, API at http://localhost:8080, health at http://localhost:8080/health, and Development Swagger at http://localhost:8080/swagger.

Without a RESEND_API_KEY, Development writes verification, password-reset, and invitation preview links to API logs. For real email delivery, configure Resend and a verified sender; see the [Setup Guide](docs/SETUP.md).

## First-use flow

1. Create an organization with your name, email, and a password of at least 12 characters.
2. Open the verification link in the email or the local API logs.
3. Sign in with the verified account.
4. Create, rename, or delete workspaces.
5. Invite team members and manage permitted roles.
6. Review recent activity.
7. Sign out to revoke the refresh token.

## API overview

| Method | Endpoint | Access | Purpose |
|---|---|---|---|
| POST | /api/v1/auth/register | Public | Register tenant and first Owner |
| POST | /api/v1/auth/verify-email | Public | Verify email |
| POST | /api/v1/auth/resend-verification | Public | Resend verification |
| POST | /api/v1/auth/login | Public | Create session |
| POST | /api/v1/auth/refresh | Refresh token | Rotate refresh token |
| POST | /api/v1/auth/logout | Refresh token | Revoke refresh token |
| POST | /api/v1/auth/password/forgot | Public | Request password reset |
| POST | /api/v1/auth/password/reset | Public | Reset password |
| POST | /api/v1/auth/invitations/accept | Public | Accept invitation |
| GET | /api/v1/me | Authenticated | Current identity |
| GET/PATCH | /api/v1/tenant | Authenticated / Owner | View or rename organization |
| GET | /api/v1/tenant/members | Owner/Admin | List members |
| POST | /api/v1/tenant/invitations | Owner/Admin | Invite teammate |
| PUT/DELETE | /api/v1/tenant/members/{id} | Owner | Manage member access |
| GET | /api/v1/tenant/audit | Owner/Admin | Activity history |
| GET/POST/PUT/DELETE | /api/v1/workspaces | Authenticated / Owner/Admin for writes | Workspace CRUD |
| GET | /health | Public | API and database health |

See [API Reference](docs/API_REFERENCE.md) for payloads, status codes, and cURL examples.

## Repository structure

~~~text
.
├── .github/workflows/ci.yml
├── docs/
├── src/api/
│   ├── Data/
│   ├── Migrations/
│   ├── Models/
│   ├── Security/
│   ├── Services/
│   └── Program.cs
├── src/web/src/
├── tests/api.tests/
├── .env.example
├── Dockerfile
├── docker-compose.yml
└── README.md
~~~

## Security and production notes

- Refresh tokens are hashed in storage; access JWTs remain valid until their one-hour expiry.
- Verification, reset, and invitation links are single-use and expire.
- Redis rate limits are distributed when Redis is reachable; the fallback is per-process.
- Development email previews write links to logs. Do not expose that mode in production.
- Configure Resend, HTTPS, managed secrets, backups, monitoring, and a production deployment strategy before going live.
- Full PostgreSQL/API/browser security testing and an independent security review are still required.

## Documentation

- [Setup Guide](docs/SETUP.md)
- [API Reference](docs/API_REFERENCE.md)
- [Architecture](docs/ARCHITECTURE.md)
- [Development Guide](docs/DEVELOPMENT.md)
- [Current Scope and Roadmap](docs/ROADMAP.md)

MIT License — see LICENSE.
