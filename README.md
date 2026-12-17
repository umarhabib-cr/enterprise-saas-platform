# Enterprise SaaS Platform

[![CI](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml/badge.svg)](https://github.com/umarhabib-cr/enterprise-saas-platform/actions/workflows/ci.yml)
![.NET 10](https://img.shields.io/badge/.NET-10.0-512BD4)
![React](https://img.shields.io/badge/React-19-149ECA)
![TypeScript](https://img.shields.io/badge/TypeScript-5.8-3178C6)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17-4169E1)
![License](https://img.shields.io/badge/License-MIT-green)

A full-stack, multi-tenant SaaS starter built with **ASP.NET Core 10**, **C#**, **React 19**, **TypeScript**, and **PostgreSQL**. It demonstrates organization registration, JWT-based authentication, tenant-scoped workspace management, role-based authorization, a responsive dashboard, and a Docker-based local development environment.

The dashboard currently uses the **Northstar** product identity.

> **Project status:** Core portfolio scope is implemented. This repository is an extensible starter/prototype, not a production-certified SaaS product. Read [Current Scope and Roadmap](docs/ROADMAP.md) before treating any planned capability as available.

## Contents

- [What it does](#what-it-does)
- [Features](#features)
- [Technology stack](#technology-stack)
- [Architecture](#architecture)
- [Quick start](#quick-start)
- [How to use the application](#how-to-use-the-application)
- [API overview](#api-overview)
- [Repository structure](#repository-structure)
- [Development and CI](#development-and-ci)
- [Security notes](#security-notes)
- [Documentation](#documentation)
- [License](#license)

## What it does

The application gives an organization a place to register, sign in, and manage workspaces within its own tenant boundary.

A new registration creates:
1. An organization (tenant).
2. The first user account for that organization.
3. An account with the `Owner` role.
4. A signed JWT access token that the frontend uses for authenticated API requests.

After signing in, the user can view their organization identity and tenant ID, see the workspaces belonging to that tenant, and create a new workspace when their role permits it.

## Features

### Authentication and identity
- Organization registration with name, full name, email, and password.
- Email normalization to lowercase before account lookup/storage.
- Password hashing with ASP.NET Core Identity's `PasswordHasher<User>`.
- Password minimum length of 12 characters during registration.
- JWT access tokens signed with HMAC SHA-256.
- One-hour token lifetime with issuer, audience, signature, and expiry validation.
- Authenticated identity endpoint at `/api/v1/me`.

### Multi-tenancy and authorization
- Tenant, user, and workspace data models.
- Tenant identity is read from the validated JWT `tenant_id` claim rather than a tenant ID supplied by the browser.
- Workspace queries are scoped to the authenticated tenant.
- Workspace creation requires the `Owner` or `Admin` role.
- Database uniqueness constraints for user email and tenant/workspace name pairs.

### Dashboard
- Responsive, dark-themed React + TypeScript interface.
- Sign-in and organization registration forms.
- API health status indicator.
- Organization and account summary.
- Workspace list, empty state, and workspace creation form.
- Session-scoped token storage using browser `sessionStorage`.
- Sign-out action.

### Developer experience
- ASP.NET Core API and Vite development server.
- PostgreSQL and Redis services defined in Docker Compose.
- API health check and Development-only Swagger UI.
- GitHub Actions workflow for API restore/build/tests, frontend build, and Docker Compose configuration validation.

## Technology stack

| Area | Technology |
|---|---|
| Backend | C#, ASP.NET Core 10 Minimal APIs |
| Authentication | JWT Bearer, ASP.NET Core PasswordHasher |
| Data access | Entity Framework Core 10 |
| Database | PostgreSQL 17, Npgsql provider |
| Frontend | React 19, TypeScript 5.8 |
| Frontend tooling | Vite 6 |
| UI styling | Custom responsive CSS |
| Cache infrastructure | Redis 7 service in Compose (not yet connected to application code) |
| Containers | Docker, Docker Compose |
| CI | GitHub Actions |
| API documentation | Swagger / OpenAPI in Development |

## Architecture

~~~mermaid
flowchart LR
    Browser["React + TypeScript dashboard"] -->|"HTTP + Bearer JWT"| API["ASP.NET Core 10 API"]
    API --> Auth["AuthService"]
    API --> Tenant["TenantContext"]
    API --> Workspace["WorkspaceService"]
    Auth --> DB[("PostgreSQL")]
    Workspace --> DB
    API --> Health["/health"]
    Redis[("Redis service")] -. "provisioned; integration pending" .-> API
~~~

The API owns authentication, authorization, tenant resolution, validation, and persistence. The frontend does not choose the tenant for workspace operations; the API derives it from the authenticated token.

## Quick start

The quickest way to run the complete local development stack is Docker Compose.

**Requirements**
- Docker Desktop (or Docker Engine) with the Docker Compose v2 plugin.
- Git.

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

Copy the example environment file and edit the local secrets:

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

Set a unique `POSTGRES_PASSWORD` and a `JWT_SIGNING_KEY` containing at least 32 bytes. Generate a strong local signing key with:

~~~bash
openssl rand -hex 32
~~~

Put the generated value in `.env` as `JWT_SIGNING_KEY`, then start the application:

~~~bash
docker compose up --build
~~~

Open these local URLs:

| Service | URL |
|---|---|
| Web dashboard | http://localhost:5173 |
| API root | http://localhost:8080 |
| API health check | http://localhost:8080/health |
| Swagger UI (Development only) | http://localhost:8080/swagger |

For background mode, use `docker compose up --build -d`. Follow logs with `docker compose logs -f` and stop the stack with `docker compose down`.

See the complete [Setup Guide](docs/SETUP.md) for environment variables, manual setup, Windows instructions, and troubleshooting.

## How to use the application

1. Open the dashboard at http://localhost:5173.
2. Select **Create organization**.
3. Enter an organization name, your name, email, and a password of at least 12 characters.
4. Submit the form. The first account is created with the `Owner` role.
5. The dashboard loads your tenant-scoped workspace list.
6. Enter a workspace name and choose **Create workspace**.
7. Sign out when finished. The browser session token is removed.

To return later, sign in with the same email and password. Registration emails are not sent by the current implementation; email verification and password recovery are future work.

## API overview

| Method | Endpoint | Authentication | Purpose |
|---|---|---|---|
| `POST` | `/api/v1/auth/register` | Public | Create an organization and its first Owner account |
| `POST` | `/api/v1/auth/login` | Public | Authenticate and receive a JWT |
| `GET` | `/api/v1/me` | Bearer token | Return the current user and tenant claims |
| `GET` | `/api/v1/workspaces` | Bearer token | List workspaces for the current tenant |
| `POST` | `/api/v1/workspaces` | Owner or Admin | Create a workspace in the current tenant |
| `GET` | `/health` | Public | Check API and database health |
| `GET` | `/` | Public | Return API name and version |

Payloads, response examples, validation rules, and error cases are documented in the [API Reference](docs/API_REFERENCE.md).

## Repository structure

~~~text
.
├── .github/workflows/ci.yml
├── docs/
│   ├── API_REFERENCE.md
│   ├── ARCHITECTURE.md
│   ├── DEVELOPMENT.md
│   ├── ROADMAP.md
│   └── SETUP.md
├── src/
│   ├── api/
│   │   ├── Data/
│   │   ├── Models/
│   │   ├── Security/
│   │   ├── Services/
│   │   └── Program.cs
│   └── web/src/
├── tests/api.tests/
├── .env.example
├── Dockerfile
├── docker-compose.yml
├── Directory.Build.props
├── global.json
└── README.md
~~~

## Development and CI

The GitHub Actions workflow currently runs three jobs:

- **API:** restore dependencies, build in Release configuration, and run the .NET test project.
- **Web:** install npm dependencies and run the TypeScript/Vite production build.
- **Compose:** validate the Docker Compose configuration using the example environment file.

The API test project currently contains workspace-service unit tests using EF Core's InMemory provider. The workflow does not currently run browser end-to-end tests, frontend unit tests, or a live multi-container integration test. The Compose job checks configuration syntax; it does not boot the services.

See the [Development Guide](docs/DEVELOPMENT.md) for local commands and CI details.

## Security notes

This repository includes basic security controls, but it is not ready to expose as a production service without further work. In particular:
- Use HTTPS and managed secrets in any deployed environment.
- Replace Development-only `EnsureCreated` schema creation with reviewed EF Core migrations.
- Add login rate limiting, account lockout or abuse controls, email verification, password reset, and refresh-token rotation/revocation.
- Add audit logging, monitoring, backups, and a security review.
- The frontend stores the access token in `sessionStorage`; protect the UI against cross-site scripting and review the token storage strategy for the intended deployment.
- Redis is currently provisioned by Compose but is not used by the API for caching, distributed state, or rate limiting.

More detail is in [Architecture](docs/ARCHITECTURE.md) and [Roadmap](docs/ROADMAP.md).

## Documentation

- [Setup Guide](docs/SETUP.md) — prerequisites, Docker setup, manual setup, configuration, and troubleshooting.
- [API Reference](docs/API_REFERENCE.md) — routes, JSON examples, status codes, and authentication.
- [Architecture](docs/ARCHITECTURE.md) — request flow, tenancy model, data model, and security design.
- [Development Guide](docs/DEVELOPMENT.md) — build, test, CI, and contribution workflow.
- [Roadmap and Current Scope](docs/ROADMAP.md) — what is implemented and what remains.

## License

This project is licensed under the [MIT License](LICENSE).
