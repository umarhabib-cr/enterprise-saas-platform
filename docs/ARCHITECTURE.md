# Architecture

## System overview

Enterprise SaaS Platform is a small full-stack multi-tenant application. The React client communicates with an ASP.NET Core Minimal API using JSON over HTTP. Authentication is stateless and uses JWT bearer tokens. PostgreSQL persists tenants, users, and workspaces.

~~~mermaid
flowchart TB
    User["Browser user"] --> Web["React 19 + TypeScript<br/>Vite dashboard"]
    Web -->|"JSON requests + Authorization: Bearer JWT"| API["ASP.NET Core 10 Minimal API"]
    API --> Auth["AuthService"]
    API --> Policy["JWT authentication + role policy"]
    API --> Context["TenantContext"]
    API --> Workspace["WorkspaceService"]
    Auth --> EF["Entity Framework Core"]
    Workspace --> EF
    EF --> PG[("PostgreSQL 17")]
    API --> Health["Health check"]
    Health --> PG
    Redis[("Redis 7 container")] -. "currently not integrated" .-> API
~~~

## Main code areas

| Path | Responsibility |
|---|---|
| `src/api/Program.cs` | Dependency registration, JWT validation, CORS, health checks, Swagger, and HTTP route mapping |
| `src/api/Models/` | Tenant, user, and workspace entities |
| `src/api/Data/AppDbContext.cs` | EF Core DbSets, relationships, and indexes |
| `src/api/Services/AuthService.cs` | Registration, login, password verification, and JWT issuance |
| `src/api/Services/WorkspaceService.cs` | Tenant-scoped workspace queries and creation |
| `src/api/Security/TenantContext.cs` | Resolves tenant ID from the authenticated HTTP principal |
| `src/web/src/App.tsx` | Login, registration, session state, workspace UI, and API requests |
| `src/web/src/styles.css` | Responsive dark dashboard styling |
| `tests/api.tests/` | API service unit tests |

## Request lifecycle

### Registration

1. The browser submits organization name, full name, email, and password to `POST /api/v1/auth/register`.
2. The API validates required values and length limits.
3. `AuthService` normalizes the email and checks for an existing global email address.
4. A tenant is created and the first user is associated with it as `Owner`.
5. ASP.NET Core `PasswordHasher<User>` creates the password hash.
6. The service issues a one-hour JWT containing subject, email, name, role, and `tenant_id` claims.
7. The response is returned to the frontend, which stores the session in `sessionStorage`.

### Authenticated workspace request

1. The frontend sends the access token in the `Authorization: Bearer` header.
2. JWT bearer middleware validates issuer, audience, signature, and lifetime.
3. `TenantContext` reads `tenant_id` from the authenticated principal.
4. `WorkspaceService` filters records by that tenant ID.
5. Workspace creation additionally passes the `WorkspaceAdmin` authorization policy, which allows `Owner` and `Admin`.
6. EF Core persists the workspace to PostgreSQL.

The API does not trust a tenant ID submitted in the workspace request body or query string.

## Data model

### Tenant

- `Id`: GUID primary key.
- `Name`: required, maximum 120 characters.
- `CreatedAt`: UTC timestamp.
- Navigation collection of users.

### User

- `Id`: GUID primary key.
- `TenantId`: required foreign key to the tenant.
- `Email`: required, maximum 254 characters, globally unique index.
- `FullName`: required, maximum 120 characters.
- `PasswordHash`: required hashed credential.
- `Role`: required, maximum 30 characters; new registrations are `Owner`.
- `CreatedAt`: UTC timestamp.

### Workspace

- `Id`: GUID primary key.
- `TenantId`: tenant identifier used for tenant scoping.
- `Name`: required, maximum 120 characters.
- `CreatedAt`: UTC timestamp.
- Unique composite index on `(TenantId, Name)`.

The current model intentionally remains small. It does not yet include membership/invitation entities, billing records, audit events, subscription plans, or workspace ownership metadata.

## Authentication and authorization

- Passwords are stored as ASP.NET Core PasswordHasher output, not plaintext.
- Access tokens use HMAC SHA-256.
- Tokens expire after one hour.
- Issuer, audience, lifetime, and signing key are validated by JWT bearer middleware.
- The signing key must contain at least 32 UTF-8 bytes.
- `GET /api/v1/me` and workspace routes require authentication.
- Workspace creation requires role `Owner` or `Admin`.
- The current registration path creates only an `Owner`; no public user invitation or role-management endpoint exists yet.

## Frontend session behavior

The frontend:
- Sends API requests to `VITE_API_URL`, defaulting to `http://localhost:8080`.
- Adds the bearer token to authenticated requests.
- Stores the session object in browser `sessionStorage`.
- Checks `/health` to display API status.
- Clears session storage and local dashboard state on sign-out.

Session storage is scoped to the browser tab session, but it is still accessible to JavaScript running on the page. A production deployment needs a reviewed browser security model and strong XSS prevention.

## Infrastructure

### PostgreSQL

PostgreSQL is the persistent data store. Docker Compose keeps its data in the named `postgres_data` volume. The API health endpoint includes a database-context health check.

### Redis

Compose starts Redis 7 with append-only persistence and a named volume. The current API does not register a Redis client, read a Redis connection string, or use Redis for caching, sessions, queues, or rate limiting. It is provisioned infrastructure only.

### Docker

The API Dockerfile uses a .NET 10 SDK build stage and an ASP.NET 10 runtime stage. Compose also starts PostgreSQL, Redis, and a Node 22 Vite development server. The Compose configuration is intended for local development, not as a production deployment blueprint.

## Current database schema behavior

In Development, `Program.cs` calls EF Core `EnsureCreated` when the API starts. This can create the initial schema for a fresh local database, but it does not provide a migration history or safely evolve an existing production schema.

No checked-in EF Core migrations currently exist. Before production use, introduce migrations and a controlled deployment migration step. Do not use `EnsureCreated` as the production database lifecycle strategy.

## CORS and network boundaries

The API allows the single configured `WEB_ORIGIN` and allows any header/method from that origin. The current browser client uses bearer tokens and does not rely on cookie authentication. The Compose setup exposes the API and frontend ports to the local host; PostgreSQL and Redis are accessible only within the Compose network by default.

## Architectural limitations

The following are not implemented yet:
- Refresh tokens, revocation, and sign-out invalidation at the server.
- Email verification and password recovery.
- Rate limiting, login throttling, lockout, and bot/abuse controls.
- User invitations, membership management, and role assignment.
- Audit logging and administrative event history.
- Workspace read-by-ID, update, and delete routes.
- Redis application integration.
- EF Core migrations and production schema rollout.
- Production HTTPS, backup/restore automation, metrics, tracing, and alerting.
