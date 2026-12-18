# Dental Practice Workspace · Phase 2 (P02) Evidence & Completion Record

- **Branch:** `feat/p02-wip` (reconciled with accepted `master` baseline, including `P00-GAP-001`..`003` and `P01-GAP-001`..`006` tracked in `docs/gap-analysis/GAP_REGISTER.csv`)
- **Tested Commit:** `19c4e1d5a9b5eba434992c232a5483b627529bba`
- **Requirements Covered:** `DC-006`, `DC-007`, `DC-008` (Discovery, booking, and reception queue)
- **Runtime Mode:** `synthetic-only` (local synthetic fixtures only; zero real patient records, zero background geolocation, zero marketplace payments, zero unapproved reminder dispatch)
- **Pinned SQL Server Image Digest (`compose.yaml`):** `mcr.microsoft.com/mssql/server:2022-latest@sha256:11927f5edc5122658e90b3a80ee36e8aef779310bf771415c1d89271859c73fd`
- **Sanitized Repomix (`docs/evidence/p02/repomix-p02.xml`):** `89` files (`LOCKFILE_IN_XML: False` — `web/package-lock.json` excluded by Repomix default patterns), SHA-256 `1e60b65d73b079cc1a30a72722b7a65b2b84f3574171d19bd35878bd33749909` (`docs/evidence/p02/repomix-p02.xml.sha256`)

## 1. Exact Schema, Domain, and API Surface

- **EF Core Migrations (`src/DentalPractice.Infrastructure/Migrations/`):**
  - `20261210170100_InitialPhase1Schema.cs`
  - `20261211053813_AddPhase2SchedulingAndDiscovery.cs`
- **P02 Domain Entities & Enums (`src/DentalPractice.Domain/`):**
  - `Clinic` (`Clinic.cs`: extended with fictional `Latitude`, `Longitude`)
  - `AppointmentStatus` (`ClinicEnums.cs`: `Booked`, `CheckedIn`, `Completed`, `Cancelled`, `NoShow`)
  - `AvailabilityRule`, `Appointment`, `SlotClaim`, `AppointmentEvent`, `IdempotencyRecord` (`SchedulingEntities.cs`)
- **P02 Backend Endpoints (`src/DentalPractice.Api/Endpoints/`):**
  - `GET /api/v1/public/clinics?town=...` (`PublicDiscoveryEndpoints.cs`)
  - `GET /api/v1/clinics/{id:int}/available-slots?date=YYYY-MM-DD&dentistId=...` (`PublicDiscoveryEndpoints.cs`)
  - `POST /api/v1/appointments`, `GET /api/v1/appointments/mine`, `GET /api/v1/appointments/{id:guid}`, `POST /api/v1/appointments/{id:guid}/reschedule`, `POST /api/v1/appointments/{id:guid}/cancel`, `POST /api/v1/appointments/{id:guid}/check-in` (`AppointmentEndpoints.cs`)
  - `GET /api/v1/reception/queue?clinicId=...&date=YYYY-MM-DD`, `GET /api/v1/reception/patients?clinicId=...` (`ReceptionEndpoints.cs`)
- **P02 Next.js UI & Proxy (`web/`):**
  - `web/app/api/web/proxy/[...path]/route.ts` (public pass-through for `public/clinics` and `clinics/{id}/available-slots`, forwards `Idempotency-Key`, rejects geolocation query params)
  - `web/app/components/PublicDiscoveryPanel.tsx` (town search, available slots, user-triggered transient Haversine sort, collapsible synthetic location test harness)
  - `web/app/components/PatientWorkspacePanel.tsx` (booking, reschedule, cancel, `409 Conflict` recovery)
  - `web/app/components/ReceptionWorkspacePanel.tsx` (clinic-scoped reception calendar, desk booking, live queue, one-click check-in)

## 2. Verification & Test Matrix Status

| Check ID | Status | Evidence & Exact Test / Command Reference |
|---|---|---|
| `P02-F01` | `PASS` | `Phase2SchedulingAndSecurityTests.P02_F01_PublicDiscoveryAndSlotProjection_AccurateFixturesAndZeroLeakage` (`docs/evidence/p02/validation-results.log`) |
| `P02-I01` | `PASS` | `Phase2SchedulingAndSecurityTests.P02_I01_ConcurrentOverlappingBookings_AllowStrictlyOneAndRejectSecondWith409` (`docs/evidence/p02/validation-results.log`) |
| `P02-I02` | `PASS` | `Phase2SchedulingAndSecurityTests.P02_I02_RescheduleIntoOccupiedSlotOrStaleVersion_RollsBackWithOriginalAndZeroOrphanClaims` (`docs/evidence/p02/validation-results.log`) |
| `P02-S01` | `PASS` | `Phase2SchedulingAndSecurityTests.P02_S01_CrossPatientAndCrossClinicAccess_DeniedWith404Or403AndZeroChanges` (`docs/evidence/p02/validation-results.log`) |
| `P02-U01` | `NOT_RUN` | UI implemented (`ReceptionWorkspacePanel.tsx`, `PatientWorkspacePanel.tsx`, `PublicDiscoveryPanel.tsx`); `npm run typecheck` and `npm run build` exited `0`, and SSR desktop/narrow/unavailable screenshots captured (`docs/evidence/p02/screenshots/`), but interactive role-based browser walkthrough of reception queue & booking was not executed. |
| `P02-A01` | `NOT_RUN` | Transient on-device Haversine sort and synthetic presets implemented in `PublicDiscoveryPanel.tsx`; static privacy audit in `validation-results.log` confirms zero coordinates transmitted or persisted; interactive browser preset-click walkthrough was not executed. |
| `P02-A02` | `NOT_RUN` | Geolocation denial/timeout/unavailable fallback implemented in `PublicDiscoveryPanel.tsx` and unexpected query params rejected in `P02_F01`; interactive browser failure-simulation walkthrough was not executed. |

### Automated Suite & Build Summary
- **`dotnet test tests/DentalPractice.Tests/DentalPractice.Tests.csproj -m:1 --disable-build-servers --logger "console;verbosity=normal"`** against `Server=.\SQLEXPRESS;Database=master;Trusted_Connection=True;TrustServerCertificate=True;`:
  - `Test Run Successful. Total tests: 13, Passed: 13, Total time: 19.9724 Seconds` (exit code `0`, covering `P00`, `P01`, and `P02`).
- **`web/` Typecheck & Build:**
  - `npm run typecheck`: exit code `0` (`Types generated successfully`).
  - `npm run build`: exit code `0` (`Compiled successfully in 1039ms`).
- **Compose Runtime Recovery (`docs/evidence/p02/runtime-recovery.log`):**
  - `Initial: /health/live=200 /health/ready=200 /web=200`
  - `DB Stopped: /health/live=200 /health/ready=503 /web=200`
  - `DB Recovered: /health/live=200 /health/ready=200 /web=200`
  - Screenshots captured via headless Microsoft Edge (`p02-desktop-available.png`, `p02-narrow-available.png`, `p02-desktop-unavailable.png`) and Compose stack torn down cleanly with `docker compose down -v`.

## 3. Open Carry-Forward Gates
- **`P01-GAP-001`** (Gate before `P03` / external deployment): Upgrade Identity/Cryptography NuGet packages to resolve `NU1902`/`NU1903` advisories.
- **`P01-GAP-002`** (Gate before `P03` / external deployment): Remove the synthetic-only JWT signing key fallback in `src/DentalPractice.Api/JwtTokenService.cs` and require explicit secret configuration outside isolated test harnesses.
- **`P01-GAP-003`** (Pre-production gate): Add server-side JWT revocation / `jti` denylist or session version validation so logged-out JWTs are rejected immediately before expiration.
- **Synthetic-only runtime:** `DentalMode` remains restricted to `synthetic-only`.
