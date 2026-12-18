# Phase P03 Completion Evidence

- **Branch:** `feat/p03-wip`
- **Master baseline (untouched):** `a0e0577b174855b587bdbef330cfe73ac0970ba2`
- **Entry hardening commit:** `279795610e4a83cf210c2dcb06115bd6c8d01ae3` (`origin/feat/p03-entry-hardening`)
- **Tested commit:** `2d69531ba8e65730dc3a55a10cc73c399657c95f`
- **Migration head:** `20261218144205_AddPhase3ChartAndAllergyProvenance` (4 migrations applied in real SQL and Docker Compose)
- **Hygiene:** Synthetic-only fictional fixtures; `DOTENV_PRESENT=False`; `docs/evidence/p02/` unmodified.

## Validation Summary

\vert{} Check \vert{} Status \vert{} Evidence \vert{}
|---|---|---|
\vert{} NuGet vulnerabilities \vert{} PASS \vert{} 0 vulnerable packages across all 5 projects (`[EXIT=0]`, `validation-results.log`) \vert{}
| Release build | PASS | `Build succeeded.` (`0 Warning(s)`, `0 Error(s)`, `[EXIT=0]`, `validation-results.log`) |
| Real-SQL automated tests | PASS | `Passed!  - Failed:     0, Passed:    27, Skipped:     0, Total:    27, Duration: 16 s - DentalPractice.Tests.dll (net10.0)` (`[EXIT=0]`, `validation-results.log`) |
\vert{} P03 chart & hardening tests \vert{} PASS \vert{} Covered in the 27 passing real-SQL tests (`Phase3ClinicalChartTests.cs`, `Phase3EntryHardeningTests.cs`) \vert{}
| Frontend typecheck & build | PASS | `npm run typecheck` (`[EXIT=0]`) and `npm run build` (`Compiled successfully in 592ms`, `Finished TypeScript in 3.0s`, `[EXIT=0]`) |
\vert{} Privacy & secret scan \vert{} PASS \vert{} `LIVE_HITS=0` for `SyntheticFallbackSigningKey`; `web/app/components` roster/reception/admin static scan clean (disclaimer text only); proxy `route.ts` forwards `Authorization` and `X-Access-Purpose` server-side \vert{}
| `P03-U01` Interactive browser UI | NOT_RUN | Browser screenshots not captured before teardown (`docs/evidence/p03/screenshots/` empty) |

## Docker Compose Runtime & Outage Recovery

```text
TIMESTAMP_UTC=2026-12-18T14:59:29.4495192+00:00
INITIAL_STATUS /health/live=200 /health/ready=200 /web=200
DB_STOPPED_STATUS /health/live=200 /health/ready=503 /web=200
RECOVERED_STATUS /health/live=200 /health/ready=200 /web=200
APPLIED_MIGRATIONS:
  - 20261210170100_InitialPhase1Schema
  - 20261211053813_AddPhase2SchedulingAndDiscovery
  - 20261218140455_HardenIdempotencyRecords
  - 20261218144205_AddPhase3ChartAndAllergyProvenance
```

## Sanitized Repomix Artifact

- **File:** `docs/evidence/p03/repomix-p03.xml` (excludes `bin/`, `obj/`, `node_modules/`, `.next/`, `docs/evidence/`, `handoff/`, `.env*`, `.git/`, images, logs)
- **Bytes:** `975415`
- **SHA-256:** `e8cd93fb08ec83378d15f8e8d71477d5d5b774b2d797f01eacc8422d15118afa` (verified against `docs/evidence/p03/repomix-p03.xml.sha256`; LF-protected via `.gitattributes`)
- **Secret scan:** 0 matches for `SyntheticFallbackSigningKey`, live `MSSQL_SA_PASSWORD`, or live `JWT_SIGNING_KEY`

## Open Rollout Questions & Limitations

- Interactive browser UI screenshots (`P03-U01` visual walkthrough) are recorded as `NOT_RUN`.
- Non-synthetic rollout questions recorded in `docs/Customer_Validation_Queue/P03_Business_Questions.md` (`CQ-P03-001`, `CQ-P03-002`, `CQ-P03-003`; `MANDATORY_GATE` before real clinical rollout, synthetic demo unaffected).
