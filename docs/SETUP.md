# Setup Guide

This guide explains how to clone, configure, run, use, and stop Enterprise SaaS Platform locally. Docker Compose is the recommended path because it starts the frontend, API, PostgreSQL, and Redis services together.

## 1. Prerequisites

### Recommended: Docker Compose

Install:
- Git.
- Docker Desktop on Windows/macOS, or Docker Engine plus the Docker Compose v2 plugin on Linux.
- A running Docker daemon.

No local .NET SDK, Node.js, or PostgreSQL installation is required when using the Compose setup.

### Manual development setup

For running the API and frontend directly on your machine, install:
- .NET 10 SDK. The repository pins SDK version `10.0.100` and allows later feature-band roll-forward.
- Node.js 22 and npm.
- PostgreSQL 17 (or a compatible supported PostgreSQL release).

Redis is included in the Docker Compose environment for infrastructure development, but the current API does not connect to it. It is not required for the current application features.

## 2. Clone the repository

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

## 3. Configure the environment

Create your local environment file from the committed template.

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

The `.env` file is ignored by Git. Do not commit real passwords, signing keys, or other secrets.

### Environment variables

| Variable | Required | Default / example | Description |
|---|---:|---|---|
| `POSTGRES_DB` | No | `saas_platform` | Database name used by PostgreSQL and the API connection string. |
| `POSTGRES_USER` | No | `saas_app` | PostgreSQL application user. |
| `POSTGRES_PASSWORD` | Yes for Compose | Replace the placeholder | PostgreSQL password. Set a unique local value. |
| `POSTGRES_PORT` | No | `5432` | Present in the template for convenience; the current Compose file does not publish PostgreSQL to the host. |
| `REDIS_PORT` | No | `6379` | Present in the template for future use; the current Compose file does not publish Redis to the host. |
| `JWT_SIGNING_KEY` | Yes for Compose | Replace the placeholder | HMAC signing secret. Must contain at least 32 UTF-8 bytes. |
| `JWT_ISSUER` | No | `EnterpriseSaaS` | Expected issuer for issued and validated tokens. |
| `JWT_AUDIENCE` | No | `EnterpriseSaaS.Web` | Expected audience for issued and validated tokens. |
| `WEB_ORIGIN` | No | `http://localhost:5173` | Allowed browser origin for API CORS. |
| `API_PORT` | No | `8080` | Host port mapped to the API container's port 8080. |

Generate a strong local JWT signing key:

~~~bash
openssl rand -hex 32
~~~

Copy the generated output into `.env`:

~~~dotenv
POSTGRES_DB=saas_platform
POSTGRES_USER=saas_app
POSTGRES_PASSWORD=replace-with-a-unique-local-password
JWT_SIGNING_KEY=paste-the-generated-hex-value-here
JWT_ISSUER=EnterpriseSaaS
JWT_AUDIENCE=EnterpriseSaaS.Web
WEB_ORIGIN=http://localhost:5173
API_PORT=8080
~~~

The example above is a template, not a production secret. Use your own generated values.

## 4. Run with Docker Compose

From the repository root:

~~~bash
docker compose up --build
~~~

The first run builds the API image and installs the frontend npm dependencies in the web container. Keep this terminal open to see service logs.

To run in the background:

~~~bash
docker compose up --build -d
docker compose ps
docker compose logs -f
~~~

### Local service URLs

| Component | URL | Notes |
|---|---|---|
| React dashboard | http://localhost:5173 | Main user interface |
| ASP.NET Core API | http://localhost:8080 | API root |
| Health endpoint | http://localhost:8080/health | Includes a PostgreSQL connectivity check |
| Swagger UI | http://localhost:8080/swagger | Available while the API environment is Development |

The Compose file sets `ASPNETCORE_ENVIRONMENT=Development`, so the API enables Swagger and creates the initial database schema using EF Core `EnsureCreated` when it starts. This is a local-development convenience only; it is not a production migration strategy.

PostgreSQL and Redis are available to the other containers on the Compose network using their service names (`postgres` and `redis`). They are not published to host ports by the current Compose file.

## 5. Create your first organization

1. Open http://localhost:5173.
2. Choose **Create organization**.
3. Enter an organization name.
4. Enter your full name and email address.
5. Choose a password with at least 12 characters.
6. Submit the form.

Successful registration creates the tenant and first user. The first user receives the `Owner` role and is returned an access token.

The dashboard then loads the tenant's workspaces. Enter a name in the workspace field and select **Create workspace**.

To sign in again, use the same email and password on the sign-in tab. The access token is held in browser `sessionStorage` for the current browser tab session.

## 6. Stop the application

Stop foreground Compose with `Ctrl+C`, or stop background services with:

~~~bash
docker compose down
~~~

This stops containers but preserves the named PostgreSQL and Redis volumes.

To remove the containers **and permanently delete their local database/cache volumes**, use:

~~~bash
docker compose down -v
~~~

Only run the volume-removal command when you are certain you do not need the local data.

## 7. Manual development setup (without the API/web containers)

Use this route when you want to run the API and Vite dev server directly from your terminal. PostgreSQL must be running and a database/user must already exist.

### Create a PostgreSQL database

Using `psql` with an administrator account, create an application user and database. Replace the sample password with a unique local value:

~~~sql
CREATE USER saas_app WITH PASSWORD 'replace-with-a-local-password';
CREATE DATABASE saas_platform OWNER saas_app;
~~~

### Start the API

In PowerShell, set the environment variables in the terminal that will run the API:

~~~powershell
$env:ConnectionStrings__Database = "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=replace-with-a-local-password"
$env:JWT_SIGNING_KEY = "paste-a-generated-secret-of-at-least-32-bytes"
$env:JWT_ISSUER = "EnterpriseSaaS"
$env:JWT_AUDIENCE = "EnterpriseSaaS.Web"
$env:WEB_ORIGIN = "http://localhost:5173"
$env:ASPNETCORE_ENVIRONMENT = "Development"

dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet run --project src/api/EnterpriseSaaS.Api.csproj
~~~

The launch profile configures the API to listen at http://localhost:8080. Swagger is available at http://localhost:8080/swagger.

For macOS/Linux, export the equivalent variables before running `dotnet run`:

~~~bash
export ConnectionStrings__Database='Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=replace-with-a-local-password'
export JWT_SIGNING_KEY='paste-a-generated-secret-of-at-least-32-bytes'
export JWT_ISSUER='EnterpriseSaaS'
export JWT_AUDIENCE='EnterpriseSaaS.Web'
export WEB_ORIGIN='http://localhost:5173'
export ASPNETCORE_ENVIRONMENT='Development'
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet run --project src/api/EnterpriseSaaS.Api.csproj
~~~

### Start the frontend

Open a second terminal.

**PowerShell**
~~~powershell
Set-Location src/web
$env:VITE_API_URL = "http://localhost:8080"
npm install
npm run dev
~~~

**macOS / Linux**
~~~bash
cd src/web
export VITE_API_URL='http://localhost:8080'
npm install
npm run dev
~~~

Open http://localhost:5173.

Note: root `.env` is used by Docker Compose for variable substitution. The API does not load a root `.env` file directly when launched with `dotnet run`; pass the API environment variables to the process as shown above.

## 8. Troubleshooting

### Docker command cannot connect to the daemon
Start Docker Desktop (Windows/macOS) or the Docker service (Linux), then verify:

~~~bash
docker info
docker compose version
~~~

### Port 5173 or 8080 is already in use
Close the process using the port. The API host port can be changed with `API_PORT` in `.env`. The Vite port is currently fixed at 5173 in the frontend configuration and Compose service.

### API reports a database connection error
Confirm that the PostgreSQL container is healthy:

~~~bash
docker compose ps
docker compose logs postgres
docker compose logs api
~~~

When running manually, verify that PostgreSQL is listening on localhost:5432 and that the database name, username, password, and connection string match.

### API fails because the JWT signing key is too short
Set `JWT_SIGNING_KEY` to a value containing at least 32 UTF-8 bytes. Generate one with `openssl rand -hex 32`.

### Registration says the email already exists
Email addresses are globally unique in the current data model, not unique per organization. Use a different email or sign in with the existing account.

### Workspace creation is unavailable
Only users with the `Owner` or `Admin` role may create workspaces. The current public registration flow creates the first account as `Owner`.

### The database does not reset after changing environment values
Compose volumes persist across restarts. `docker compose down` preserves the data. To remove the local database volume, use `docker compose down -v` with care.

### Swagger is not available
Swagger is enabled only when `ASPNETCORE_ENVIRONMENT` is `Development`. The provided Compose configuration and API launch profile use Development.

## 9. Production warning

The provided Docker Compose setup is for local development and demonstration. Before any production deployment, implement and verify database migrations, HTTPS/reverse proxy configuration, production secrets, backups, authentication hardening, monitoring, and a security review. See [Roadmap](ROADMAP.md).
