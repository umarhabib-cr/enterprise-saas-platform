# Setup Guide

Docker Compose is the recommended way to run the complete local stack.

## 1. Requirements

For Docker setup, install Git and Docker Desktop (Windows/macOS) or Docker Engine plus Docker Compose v2 (Linux). A local .NET SDK, Node, PostgreSQL, or Redis installation is not required.

For manual development, install .NET SDK 10.0.100 (or allowed later feature-band), Node.js 22, PostgreSQL 17, and optionally Redis.

## 2. Clone

~~~bash
git clone https://github.com/umarhabib-cr/enterprise-saas-platform.git
cd enterprise-saas-platform
~~~

## 3. Configure environment

Windows PowerShell:

~~~powershell
Copy-Item .env.example .env
notepad .env
~~~

macOS/Linux:

~~~bash
cp .env.example .env
nano .env
~~~

The root .env is ignored by Git. Never commit real credentials.

| Variable | Required | Purpose |
|---|---|---|
| POSTGRES_DB | No | PostgreSQL database (default saas_platform). |
| POSTGRES_USER | No | PostgreSQL application user (default saas_app). |
| POSTGRES_PASSWORD | Yes for Compose | Unique local PostgreSQL password. |
| REDIS_CONNECTION | No | Redis endpoint; Compose uses redis:6379. |
| JWT_SIGNING_KEY | Yes for Compose | HMAC secret of at least 32 UTF-8 bytes. |
| JWT_ISSUER | No | JWT issuer (default EnterpriseSaaS). |
| JWT_AUDIENCE | No | JWT audience (default EnterpriseSaaS.Web). |
| WEB_ORIGIN | No | Allowed browser origin (default http://localhost:5173). |
| PUBLIC_WEB_URL | No | Browser base URL used for verification/reset/invite links. |
| API_PORT | No | Host API port (default 8080). |
| RESEND_API_KEY | No | Resend API key for real email delivery. |
| EMAIL_FROM | No | Sender identity verified with Resend. |

Generate a local JWT key:

~~~bash
openssl rand -hex 32
~~~

Set your own values in .env:

~~~dotenv
POSTGRES_DB=saas_platform
POSTGRES_USER=saas_app
POSTGRES_PASSWORD=replace-with-a-unique-local-password
JWT_SIGNING_KEY=paste-your-generated-64-character-hex-secret-here
JWT_ISSUER=EnterpriseSaaS
JWT_AUDIENCE=EnterpriseSaaS.Web
WEB_ORIGIN=http://localhost:5173
PUBLIC_WEB_URL=http://localhost:5173
API_PORT=8080
~~~

### Transactional email

Resend is optional for local Development. For actual email delivery:
1. Create a Resend account.
2. Verify a sender domain/address with the provider.
3. Set RESEND_API_KEY in .env.
4. Set EMAIL_FROM to the verified sender.
5. Set PUBLIC_WEB_URL to the URL where the browser app will be opened.

Without RESEND_API_KEY in Development, the API logs preview links for verification, password reset, and invitations. This preview mode is local-development only; do not expose it in a public environment.

## 4. Start the stack

~~~bash
docker compose up --build
~~~

For detached mode:

~~~bash
docker compose up --build -d
docker compose ps
docker compose logs -f
~~~

Open:

| Service | URL |
|---|---|
| Dashboard | http://localhost:5173 |
| API | http://localhost:8080 |
| Health | http://localhost:8080/health |
| Swagger | http://localhost:8080/swagger (Development only) |

The API runs EF Core migrations during startup. PostgreSQL and Redis are available on the internal Docker network; their ports are not published to the host by default.

## 5. Create and verify your account

1. Select Create one on the sign-in page.
2. Enter organization name, full name, email, and a password of at least 12 characters.
3. Submit registration.
4. If Resend is not configured, open a second terminal and run:

~~~bash
docker compose logs -f api
~~~

5. Find the development preview link for the verification email and open it.
6. Return to the dashboard and sign in.

When Resend is configured, use the verification link delivered by email. Unverified users cannot sign in.

## 6. Dashboard usage

- Workspaces: Owner/Admin can create, rename, and delete workspaces.
- Members: Owner/Admin can invite teammates. Admins can invite Members; Owners can invite Members or Admins.
- Roles: Owner can change a non-owner account between Admin and Member, or remove a non-owner member.
- Organization: Owner can rename the organization.
- Activity: Owner/Admin can review recent audit events.
- Password recovery: choose Forgot password, request a link, and set a new password. New passwords must be at least 12 characters.
- Session: access tokens refresh automatically. Sign out revokes the current refresh token.

## 7. Stop and remove data

Stop foreground Compose with Ctrl+C, or run:

~~~bash
docker compose down
~~~

Named volumes are preserved. To permanently delete local PostgreSQL and Redis data:

~~~bash
docker compose down -v
~~~

Do not use -v if you need to retain local database/cache content.

## 8. Manual development setup

Create a PostgreSQL role and database:

~~~sql
CREATE USER saas_app WITH PASSWORD 'replace-with-a-local-password';
CREATE DATABASE saas_platform OWNER saas_app;
~~~

Redis is optional for manual development. Start a local Redis server and set REDIS_CONNECTION=localhost:6379 to use distributed rate limiting. Without it, rate limits fall back to in-process memory.

### Run the API (PowerShell)

~~~powershell
$env:ConnectionStrings__Database = "Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=replace-with-a-local-password"
$env:JWT_SIGNING_KEY = "paste-a-generated-secret-of-at-least-32-bytes"
$env:JWT_ISSUER = "EnterpriseSaaS"
$env:JWT_AUDIENCE = "EnterpriseSaaS.Web"
$env:WEB_ORIGIN = "http://localhost:5173"
$env:PUBLIC_WEB_URL = "http://localhost:5173"
$env:ASPNETCORE_ENVIRONMENT = "Development"
# Optional: $env:REDIS_CONNECTION = "localhost:6379"
# Optional: $env:RESEND_API_KEY = "your-resend-api-key"

dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet run --project src/api/EnterpriseSaaS.Api.csproj
~~~

### Run the API (macOS/Linux)

~~~bash
export ConnectionStrings__Database='Host=localhost;Port=5432;Database=saas_platform;Username=saas_app;Password=replace-with-a-local-password'
export JWT_SIGNING_KEY='paste-a-generated-secret-of-at-least-32-bytes'
export JWT_ISSUER='EnterpriseSaaS'
export JWT_AUDIENCE='EnterpriseSaaS.Web'
export WEB_ORIGIN='http://localhost:5173'
export PUBLIC_WEB_URL='http://localhost:5173'
export ASPNETCORE_ENVIRONMENT='Development'
# Optional: export REDIS_CONNECTION='localhost:6379'
# Optional: export RESEND_API_KEY='your-resend-api-key'
dotnet restore src/api/EnterpriseSaaS.Api.csproj
dotnet run --project src/api/EnterpriseSaaS.Api.csproj
~~~

The API launch profile listens on http://localhost:8080. Migrations run automatically during startup.

### Run the frontend

PowerShell:

~~~powershell
Set-Location src/web
$env:VITE_API_URL = "http://localhost:8080"
npm install
npm run dev
~~~

macOS/Linux:

~~~bash
cd src/web
export VITE_API_URL='http://localhost:8080'
npm install
npm run dev
~~~

Open http://localhost:5173. The root .env file is read by Docker Compose; it is not automatically loaded by dotnet run.

## 9. Troubleshooting

**Docker daemon unavailable:** start Docker Desktop/Engine and verify with docker info and docker compose version.

**API cannot connect to PostgreSQL:** check docker compose ps, docker compose logs postgres, and docker compose logs api. Confirm database name, user, and password.

**JWT key too short:** generate a new value with openssl rand -hex 32.

**Email not delivered:** in Development without Resend, use the link printed in API logs. For actual delivery, verify EMAIL_FROM and configure RESEND_API_KEY.

**Redis unavailable:** the API logs a warning and falls back to per-process rate counters. This fallback is not shared across replicas.

**Schema/migration issue:** inspect API startup logs. Do not delete named volumes unless the local data can be discarded.

**Swagger unavailable:** Swagger is enabled only when ASPNETCORE_ENVIRONMENT is Development.

## 10. Production warning

Compose is a local development environment. Public deployment still needs HTTPS, managed secrets, reliable Redis, database backups, monitoring, production hosting, and security/end-to-end verification. See the roadmap.
