# P05 Completion Record

**Engineering review verdict: P05 — PASS WITH ACCEPTED LIMITATIONS.** The implementation commit is pinned below; this reconciliation publishes sanitized evidence and records retained qualification limits. P06 (`DC-018`–`DC-020`) AI-Assisted Clinical Documentation is authorized. This is not authorization for non-synthetic clinical use, production rendering, or clinical terminology approval.

## PHASE ACCEPTANCE

| ID | Status | Evidence and limits |
|---|---|---|
| `P05-F01` | **PASS** | Real-SQL approval-snapshot rendering tests passed. Fresh synthetic `en` and `en-ml` PDFs reached `Ready` through the clean Linux Compose API. No issuance language or clinical advice is generated. |
| `P05-I01` | **PASS** | The Phase 5 migration/audit-trigger test passed in the full Release suite; the migration-count assertion is **7**. No migration was added for the Unicode follow-up. |
| `P05-S01` | **PASS** | API and proxy owner/clinic scope checks passed: owner patient listing and downloads succeeded; cross-patient, receptionist, and guessed document access returned `404`; allow and deny audit rows were present without PHI or storage keys. |
| `P05-F02` | **PASS** | Direct API and Next.js proxy returned byte-identical PDF bodies for both locales, with matching SHA-256, `%PDF-`, `application/pdf`, `no-store`, `nosniff`, and attachment disposition. The Next.js response omitted `Content-Length`; see `P05-GAP-001`. Regular-browser inline preview is not accepted as verified. |
| `P05-U01` | **PASS** | Patient self-scope list/status/download, empty state, expiry/unauthorized messaging, and generic denied/unavailable UX were exercised or captured in the supplied Stage 2 evidence. The regular-browser `blob:` iframe path remains blocked/pending; see `P05-GAP-003`. |
| `P05-A01` | **PASS — Category A technical shaping only** | Owner-reported visual review of the one-page `en-ml` Unicode stress-test using three JPEG preview screenshots (top, middle, bottom) at 104% zoom confirmed glyph shaping, mixed-script text, numerals, wrapping, watermarks, and approval reference with zero `?`/missing glyphs. This is **not** a language-quality, clinical-terminology, or professional-layout PASS. Category B and multi-page verification remain open; see `P05-GAP-006` and [`SAMPLE_MANIFEST.md`](./SAMPLE_MANIFEST.md). |
| `P04-GAP-002` | **RETAINED** | Unicode serialization and SQL `nvarchar` storage were verified. The six original source-integrity requirements listed below must still be demonstrated before affected approved documents are rendered or exposed. This gap is not fully closed. |
| `P04-GAP-005` | **PARTIALLY ACCEPTED** | Exact/mismatched replay after revocation returned `403` without leaking the stored response. The in-flight revocation race was **NOT_RUN** and remains a pre-production qualification item. |

The six `P04-GAP-002` requirements still requiring demonstration are: (1) exclusive immutable snapshot source; (2) draft edits cannot alter approved content; (3) an amendment creates a separately traceable version; (4) historical reproducibility; (5) approval, clinician, and version traceability; and (6) no silent mutable substitution during regeneration. Unicode round-trip correction alone does not close these requirements.

### Explicitly open verification gates

| Check | Status | Limit |
|---|---|---|
| QuestPDF `2026.9.2` production/commercial eligibility | **BLOCKED** | Owner/legal must confirm Community eligibility or a suitable commercial license. |
| Forced-failure Retry Render browser click | **NOT_RUN** | Retry UI is implemented and the backend/API path is tested; no live browser failure was forced. |
| Regular-browser inline `blob:` iframe preview | **BLOCKED** | Embedded Chromium returned `ERR_BLOCKED_BY_CLIENT`; regular-browser behavior is unverified. |
| Formal `DC-017` reviewer membership/access policy | **BLOCKED** | Owner must define and approve reviewer identity, scope, least privilege, purpose, revocation, and audit policy. |
| Multi-page Malayalam layout and repeated watermark | **NOT_RUN** | The visual review covered one page only. |
| Category B language quality and clinical terminology | **OPEN — P06 bounded refinement** | Current sample is Category A technical Unicode stress-test evidence only; illustrative words are not approved clinical terminology. |
| Independent source/checksum/runtime verification | **PENDING** | Review verdict is recorded, but an independent source, checksum, and runtime verification is not archived in this evidence set. |

## GAP-ANALYSIS RECORDS

[`GAP_REGISTER.csv`](../../gap-analysis/GAP_REGISTER.csv) retains the existing P01–P04 history and the P04 canonical Repomix reference SHA-256 `CAD85859E1E97C74AA71E37C6A9188F86A59974B870E9AF3B7F183EDF6DD3532`. `P04-GAP-002` and `P04-GAP-005` record the reviewed P05 disposition and retained qualification limits; independent source/checksum/runtime verification remains pending.

New P05 records:

| Gap | Status | Disposition |
|---|---|---|
| `P05-GAP-001` | **ACCEPTED — non-blocking limitation** | Next.js 16 App Router omits explicit PDF `Content-Length`; body bytes and SHA-256 match direct API responses. |
| `P05-GAP-002` | **ACCEPTED — presentation limitation** | Patient document list omits approval/revision number; UI uses an opaque document reference and template version. Owner policy is needed. |
| `P05-GAP-003` | **BLOCKED** | Embedded Chromium blocked `blob:` iframe navigation; regular-browser preview remains unverified; safe PDF download works. |
| `P05-GAP-004` | **NOT_RUN** | Live forced-failure/retry browser click was not exercised. Backend/API SQL verification passed. |
| `P05-GAP-005` | **BLOCKED — mandatory commercial licensing gate** | QuestPDF `2026.9.2` production/commercial use requires owner/legal eligibility confirmation or a commercial license. |
| `P05-GAP-006` | **OPEN — bounded refinement during P06 integration** | Category A is a technical Unicode stress-test only. Category B realistic bilingual layout, native Malayalam review, and multi-page pagination/watermark verification remain required; clinical terminology approval is mandatory before non-synthetic clinical rollout. |

The original implementation and verification snapshot are pinned to commit [`3dec8f74556986fb40af6b7733c7f8917a58bb89`](https://github.com/hashidemuhammed/dental-practice-workspace/commit/3dec8f74556986fb40af6b7733c7f8917a58bb89). The pinned Repomix file is [available at that commit](https://github.com/hashidemuhammed/dental-practice-workspace/blob/3dec8f74556986fb40af6b7733c7f8917a58bb89/docs/evidence/p05/repomix-p05.xml); its SHA-256 is `7FFD271FE870A638A28183E7DAB8648AEB02B5B7815973FEBC254E914E58B308`. The archive is intentionally historical and is not regenerated to include this reconciliation or the subsequently published sample media.

## CUSTOMER VALIDATION QUEUE

[`P05_Business_Questions.md`](../../Customer_Validation_Queue/P05_Business_Questions.md) records the missing Set 01/03/04 documents and S01–S07 fixture mapping, and the unresolved QuestPDF commercial eligibility, bilingual-vs-separate locale policy, supersession/expiry/retention, private-storage encryption/backup/KMS, formal `DC-017` reviewer access, Malayalam terminology/language quality, and professional/multi-page layout decisions. The current PDF is Category A only; Category B is bounded refinement during authorized P06 integration. For each undecided area the safe fallback is **NONE** beyond synthetic-only evaluation; no policy or approval is inferred.

Outstanding P03/P04 clinical governance gates remain prerequisites to non-synthetic use. There is no email/WhatsApp delivery, external file share, public storage URL, live issuance, or autogenerated clinical advice.

## Verification record

### Unicode root cause and correction

The original Stage 1b PowerShell here-string-to-Python stdin pipeline used `$OutputEncoding` code page **20127 (US-ASCII)**; console output was UTF-8. SQL inspection of the original approved row proved that literal U+003F (`UNICODE(SUBSTRING(...)) = 63`) characters were stored before rendering: Findings and PatientInstructions each had 455 question marks and zero Malayalam code points; `ContentSnapshotJson` had 953 question marks and zero Malayalam code points. The inspected columns were all `nvarchar`, including `ApprovalSnapshots.ContentSnapshotJson` as `nvarchar(max)`. No lossy DB mapping or backend ASCII text conversion was found.

The fresh synthetic workflow was submitted from a standalone UTF-8 Python file, not PowerShell stdin. Before rendering, SQL verified Malayalam code points and zero question marks in all 10 source/snapshot fields: Findings **693**, PatientInstructions **616**, ClinicianNotes **83**, SyntheticMedicationName **83**, Dose **2**, Frequency **2**, Duration **2**, Route **2**, LineInstructions **77**, and ContentSnapshotJson **1,560**. `SqlEncounterWorkflowService.cs` now uses a snapshot-specific encoder that writes Basic Latin and Malayalam literally; the snapshot remains UTF-8-digested. No migration was required.

### Automated, runtime, and proxy checks

- Full real-SQL Release suite after the serializer change: **37 passed, 0 failed, 0 skipped**. It included the 7-migration count, `P04-GAP-002`, replay-after-revocation `P04-GAP-005`, `P05-F01`, `P05-I01`, `P05-S01`, and `P05-F02`.
- Compose `db`, `api`, and `web`: **healthy**; `migrate`: exit **0**; 7 EF migrations.
- `scripts/smoke.py`: exit **0** (Stage 2 verification; not rerun for this documentation-only stage).
- `npm run typecheck` and `npm run build`: exit **0** (Stage 2 verification; not rerun for this documentation-only stage).
- Live proxy checks: owner list/status/download succeeded; cross-patient, receptionist, and guessed IDs returned `404`; unauthenticated proxy returned `401`; POST without the CSRF header was blocked; allow/deny audit rows contained no PHI or private keys.
- Direct API and proxy PDF byte arrays were identical and matched the sample hashes. The proxy omitted `Content-Length`; the verified response byte count and SHA-256 are recorded in `SAMPLE_MANIFEST.md`.
- Six existing PNG screenshots and both regenerated PDFs are hashed in [`manifest.md`](./manifest.md). Repomix v1.19.0 packed **139 files** into an LF-only archive of **1,726,852 bytes** (36,128 LF bytes, 0 CRLF bytes), SHA-256 `7FFD271FE870A638A28183E7DAB8648AEB02B5B7815973FEBC254E914E58B308`. Archive path scan found **0** forbidden entries; combined high-confidence secret scan over the archive and `git diff` reported **HITS=0**. Exclusions are listed in `manifest.md`.
- The previously reported runtime outcomes were not accompanied by archived verbatim logs: the original dotnet test/TRX output, Compose health/inspect/log captures, `smoke.py` output, npm typecheck/build logs, live proxy request/response/audit transcript, and standalone UTF-8 SQL verification transcript are not present in this evidence set. This reconciliation does not recreate or claim to preserve those historical logs. Independent source, checksum, and runtime verification remains pending.

The three owner preview captures used for Malayalam review were JPEG at 104% zoom. The six PNGs in the repository are separate dentist/patient UI screenshots; they are not represented as the three Malayalam preview captures.

## CONTINUITY

- P04 implementation: `2e01373bd90a94176f5a86e536aabaf769178f90`
- P04 merge baseline: `4880738687d6354370314479fda363c0577d8eb6` on `master` (no `main` branch exists).
- P04 closure: `610975266563d5ca9f0bec1f727e38ed238f0ee7`
- P05 implementation commit: [`3dec8f74556986fb40af6b7733c7f8917a58bb89`](https://github.com/hashidemuhammed/dental-practice-workspace/commit/3dec8f74556986fb40af6b7733c7f8917a58bb89)
- P05 implementation Repomix: 139 files, 1,726,852 bytes, SHA-256 `7FFD271FE870A638A28183E7DAB8648AEB02B5B7815973FEBC254E914E58B308` (historical artifact retained unchanged).
- Current branch: `feat/p05-wip`; evidence publication is a separate docs/evidence reconciliation commit.
- Review verdict: **P05 — PASS WITH ACCEPTED LIMITATIONS**; P06 (`DC-018`–`DC-020`) is authorized.

No `feat/p04-wip` changes or root `repomix-p04.xml` deletion occurred. No push or merge into `main` is authorized by this record. Independent source/checksum/runtime verification and all stated production/clinical qualification gates remain open; P06 authorization does not change the synthetic-only clinical boundary.
