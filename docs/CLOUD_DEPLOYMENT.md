# RunBase Cloud Deployment

This document tracks the current cloud deployment direction after moving away from the original Azure-only plan.

## Target Architecture

```text
Frontend: Vercel
API: Containerized ASP.NET Core Web API
Database: Neon Postgres
CI: GitHub Actions
Production rollout: Manual
```

## Database

Current database provider:

```text
Neon Postgres
```

Required connection string shape:

```text
ConnectionStrings__DefaultConnection=Host=<neon-host>;Database=<database>;Username=<user>;Password=<password>;SSL Mode=VerifyFull
```

Use the database endpoint hostname and a trusted root CA so Npgsql can verify the certificate
and hostname. Keep credentials in the deployment environment. Use a direct, unpooled connection
for migrations and backups, with a database role that owns the application schema. Give the
runtime role table access and read access to `__EFMigrationsHistory` so it can verify readiness.
[Npgsql TLS reference](https://www.npgsql.org/doc/security.html) ·
[Neon connection pooling](https://neon.com/docs/connect/connection-pooling)

### Apply and verify migrations

1. Check out the release commit and confirm its GitHub Actions checks passed. Identify the previous live
   commit, the production database branch and its last applied migration.
2. Verify the Neon history window and record a recovery point. Rehearse the migration on an isolated
   branch before using the production database. Include any data backfill in the rehearsal.
3. Schedule a maintenance window and pause application writes for the release ending in
   `20261201000400_UseCivilBillingDates`. It replaces the refresh-token storage format, adds order
   integrity constraints and converts billing dates. The previous API requires the previous schema.
4. Set `ConnectionStrings__DefaultConnection` in the migration process environment using the direct
   migration-role connection. Review the idempotent SQL, then apply the migrations once.

   ```bash
   cd backend
   dotnet tool restore --tool-manifest dotnet-tools.json
   dotnet tool run dotnet-ef migrations script --idempotent --project src/RunBase.Infrastructure --startup-project src/RunBase.Api
   dotnet tool run dotnet-ef database update --project src/RunBase.Infrastructure --startup-project src/RunBase.Api
   ```

5. Compare the newest production migration in `__EFMigrationsHistory` with the release's latest
   migration. Publish the tested commit on Render, then verify that `/health/ready` returns HTTP 200
   and reports that commit.
6. Publish the same commit on Vercel. Expose Vercel system environment variables and confirm that
   `/health` reports the tested commit. Open `/login`, verify an authenticated read and resume writes.

The refresh-token migration is forward-only for session data. Its downgrade discards refresh sessions,
so users would have to sign in again. Prefer a forward fix. If recovery requires the previous release,
restore its compatible database state and review the impact of writes since the recovery point before
restoring traffic.

### Back up and rehearse recovery

Record who owns recovery, the acceptable data-loss and downtime targets, and the backup retention
needed to meet them. Confirm the Neon point-in-time history window matches those targets and keep
encrypted backups under separate access control when you need independent retention.

Rehearse restoring to a separate branch or database and confirm the schema, row counts and application
reads with the encryption key matching that backup. Record the actual restore duration. A production
point-in-time restore can discard writes after the chosen point. Identify those writes and pause writers
before approving recovery or promoting the restored database.
[Neon point-in-time recovery](https://neon.com/docs/postgres/backup-restore/branch-restore)

Store the matching `Security__SensitiveData__Key` in the secret manager, separately from database
backups. Changing this key changes both decryption and email lookup hashes. Plan rotation as a data
migration that preserves decryptability and regenerated lookup hashes.

## API Container

Build the API image from the backend folder:

```bash
cd backend
docker build -t runbase-api:local .
```

Run locally:

```bash
docker run --rm -p 8080:8080 \
  -e ASPNETCORE_ENVIRONMENT=Production \
  -e ConnectionStrings__DefaultConnection='<connection-string>' \
  -e Auth__Jwt__SigningKey='<strong-secret>' \
  -e Auth__Bootstrap__SetupKey='<strong-one-time-setup-secret>' \
  -e Security__SensitiveData__Key='<base64-32-byte-key>' \
  runbase-api:local
```

Validate:

```bash
curl http://localhost:8080/health
curl --fail http://localhost:8080/health/ready
```

`/health` confirms the API process can handle requests. `/health/ready` returns 503 if PostgreSQL is
unavailable or required EF migrations are missing. Apply the migrations to the target database before
using the API. The response includes the deployed Git SHA on Render.

## Required API Environment Variables

```text
ASPNETCORE_ENVIRONMENT=Production
ConnectionStrings__DefaultConnection
Auth__Jwt__SigningKey
Auth__Bootstrap__SetupKey
Security__SensitiveData__Key
Frontend__AllowedOrigins__0
```

Set `Frontend__AllowedOrigins__0` to the exact Vercel frontend origin.

`Auth__Bootstrap__SetupKey` must contain at least 32 bytes in production. Configure it in Render before deploying this version. It authorizes only the initial administrator creation and is never used as a login credential.

When the database has no users, the login page opens the initial account form. A database still containing the previous automatic `admin@runbase.local` account is also eligible: completing setup replaces only that legacy account, preserves every other user, and invalidates the legacy sessions. Once the legacy account is gone and a real account exists, the setup endpoint returns `409 Conflict` and cannot create additional users.

## API Hosting - Render

Render builds the API from the repository Dockerfile, provides the public HTTPS endpoint and stores
environment variables. Verify `/health/ready` during the rollout.

Render manual settings for this monorepo:

```text
Runtime: Docker
Root Directory: backend
Dockerfile Path: ./Dockerfile
Docker Build Context Directory: .
Health Check Path: /health
Auto-Deploy: Off
```

The repository also includes `render.yaml` with the same service shape for Blueprint-based setup.
The Blueprint uses `/health` during this rollout because automatic Blueprint sync can update the probe
as soon as a config change reaches the linked branch. Switch to `/health/ready` after the new API is
live and its database migration has been verified. [Render Blueprint sync](https://render.com/docs/infrastructure-as-code#disabling-automatic-sync)

## Frontend

Frontend target:

```text
Vercel
```

Required frontend environment variable:

```text
NEXT_PUBLIC_API_BASE_URL=https://<api-domain>
```

After the API is published, update the API CORS setting:

```text
Frontend__AllowedOrigins__0=https://<vercel-domain>
```

## GitHub Actions CI

The workflow `.github/workflows/backend-ci.yml` runs on pushes and pull requests that change backend,
frontend, Render config or the workflow itself. It can also be run manually from GitHub Actions.

Pipeline checks:

```text
Backend: restore, build, xUnit tests
Frontend: npm ci, Vitest, Next.js production build, Playwright
API container: Docker build and smoke test on disposable PostgreSQL, before and after migrations
```

Production publication follows the manual rollout above. Keep Git-triggered production deployments
disabled in Render and Vercel so a push cannot publish code before a required database migration.
Confirm the live service settings before the rollout. [Render deploy settings](https://render.com/docs/deploys#configuring-auto-deploys) · [Vercel Git configuration](https://vercel.com/docs/project-configuration/git-configuration)

## Security Notes

- Rotate any database password that was exposed in terminal output, chat, screenshots, or logs.
- Prefer pooled Neon connection strings for high-concurrency or serverless-style deployments.
- Do not expose Scalar/OpenAPI in production unless intentionally enabled behind access control.
