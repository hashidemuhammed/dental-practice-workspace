# P00 — Synthetic Runtime Foundation Completion Record

- **Tested Implementation Commit:** `d656450cf5f662981792201531aed751ca93ecd1` (Tag: `v0.0.0-p00`)
- **Baseline Adoption Commit:** `8337ed183febbfd578d4719651f06b8888d250a5`
- **SQL Image Pinning & Closure Evidence Commit:** `d8c288698f94dcf2ded9e4fee6b39122952b7238`
- **Pinned SQL Server Image:** `mcr.microsoft.com/mssql/server:2022-latest@sha256:11927f5edc5122658e90b3a80ee36e8aef779310bf771415c1d89271859c73fd` (Version `16.0.4315.2`)

## Delivered Scope & Guardrails
- Modular .NET 10 API (`dotnet build src/DentalPractice.Api/DentalPractice.Api.csproj`) and Next.js web shell (`web/`).
- Fail-closed synthetic mode enforcement via `DentalMode=synthetic-only`.
- Idempotent SQL initialization (`sql/0001_foundation.sql`) seeding `Synthetic clinic A` and `Synthetic clinic B`.
- Health (`/health`) and readiness (`/ready`) endpoints verified across `200 -> 503 -> 200` database interruption and recovery.
