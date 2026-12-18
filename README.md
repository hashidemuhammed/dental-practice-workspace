# Dental Practice Workspace · P00 baseline v0.1.0

This starter builds a local synthetic workspace, modular .NET 10 API, and SQL Server foundation over Docker Compose. It contains two fictional clinics and no clinical records. P01 adds scoped identity and the product migration chain. Later phases deliver the clinic, scheduling, clinician and patient workflows described in the FDE sets.

## Local Compose

Use an approved SQL Server-compatible Docker host. From the extracted archive, verify SOURCE_MANIFEST.sha256, copy .env.example to .env, set MSSQL_SA_PASSWORD to a strong local synthetic password without semicolons or whitespace, and set `JWT_SIGNING_KEY` to a locally generated secret of at least 32 bytes (for example in PowerShell: `[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`). The demo API uses the internal synthetic database credential and a development-only certificate setting; deployment must use separately approved least-privilege credentials and service validation.

```sh
sha256sum -c SOURCE_MANIFEST.sha256
cp .env.example .env
# Edit .env before running Compose. Keep it out of Git and Repomix.
docker compose config --quiet
docker compose up --build -d
docker compose ps -a
python3 scripts/smoke.py
```

Open http://127.0.0.1:3000. Expect schema 1 and two synthetic clinics only after SQL startup and the separate migration service complete. API readiness is http://127.0.0.1:8000/health/ready. The DB is not published to the host. Stop with docker compose down, retaining its local named volume. For a fresh rehearsal use an isolated project name and available host ports and avoid deleting data in shared environments.

## Native build and degraded smoke

Use SDK 10.0.404, Node 24 and Python 3 for the smoke script. Run dotnet restore src/DentalPractice.Api/DentalPractice.Api.csproj --locked-mode and dotnet build src/DentalPractice.Api/DentalPractice.Api.csproj -c Release. In web, run npm ci, npm run typecheck, npm run build, and npm run start -- --hostname 127.0.0.1 --port 3000. Start the API at 127.0.0.1:8000 with ASPNETCORE_URLS on loopback. Configure DENTAL_API_ORIGIN for alternate local ports. If SQL is missing or the connection is unset, python3 scripts/smoke.py --unavailable checks the real degraded path. DentalMode defaults to synthetic-only and any other mode is rejected.

## Source handoff

Attach exact tested commit, migration and Compose evidence, tests and browser evidence plus sanitized Repomix. See handoff/00_P00_HANDOFF.md for authoring checks and remaining acceptance. The source manifest covers the application and starter documents. No external hosting, credentials, real patient processing or development-phase approval is implied.
