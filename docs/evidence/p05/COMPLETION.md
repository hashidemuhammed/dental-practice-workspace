# P05 Completion Record

**Disposition: P05 implementation verification is prepared for owner review; final closure is not authorized yet.** This record does not authorize clinical use, production rendering, a final commit, or the next phase. All use remains synthetic-only.

## PHASE ACCEPTANCE

| ID | Status | Evidence and limits |
|---|---|---|
| `P05-F01` | **PASS** | Real-SQL approval-snapshot rendering tests passed. Fresh synthetic `en` and `en-ml` PDFs reached `Ready` through the clean Linux Compose API. No issuance language or clinical advice is generated. |
| `P05-I01` | **PASS** | The Phase 5 migration/audit-trigger test passed in the full Release suite; the migration-count assertion is **7**. No migration was added for the Unicode follow-up. |
| `P05-S01` | **PASS** | API and proxy owner/clinic scope checks passed: owner patient listing and downloads succeeded; cross-patient, receptionist, and guessed document access returned `404`; allow and deny audit rows were present without PHI or storage keys. |
| `P05-F02` | **PASS** | Direct API and Next.js proxy returned byte-identical PDF bodies for both locales, with matching SHA-256, `%PDF-`, `application/pdf`, `no-store`, `nosniff`, and attachment disposition. The Next.js response omitted `Content-Length`; see `P05-GAP-001`. Regular-browser inline preview is not accepted as verified. |
| `P05-U01` | **PASS** | Patient self-scope list/status/download, empty state, expiry/unauthorized messaging, and generic denied/unavailable UX were exercised or captured in the supplied Stage 2 evidence. The regular-browser `blob:` iframe path remains blocked/pending; see `P05-GAP-003`. |
| `P05-A01` | **PASS** | Owner-reported visual review of the regenerated single-page `en-ml` sample using three JPEG preview screenshots (top, middle, bottom) at 104% zoom confirmed the specified Malayalam shaping, mixed-script text, numerals, wrapping, watermarks, and approval reference with zero `?`/missing glyphs. Multi-page watermark repetition was not visually tested; formal `DC-017` review remains open. Details are in [`SAMPLE_MANIFEST.md`](./SAMPLE_MANIFEST.md). |
| `P04-GAP-002` | **PASS** | Immutable approved snapshot source integrity, digest verification, raw Malayalam preservation in `ContentSnapshotJson`, and the complete SQL workflow passed. Closure still awaits final committed P05 SHA and independent review. |
| `P04-GAP-005` | **PASS** | The full SQL suite passed the exact/mismatched replay-after-grant-revocation scenario: `403` and no stored response leak. Revocation during an already in-flight replay was **NOT_RUN** and remains pre-production hardening. |

### Explicitly open verification gates

| Check | Status | Limit |
|---|---|---|
| QuestPDF `2026.9.2` production/commercial eligibility | **BLOCKED** | Owner/legal must confirm Community eligibility or a suitable commercial license. |
| Forced-failure Retry Render browser click | **NOT_RUN** | Retry UI is implemented and the backend/API path is tested; no live browser failure was forced. |
| Regular-browser inline `blob:` iframe preview | **BLOCKED** | Embedded Chromium returned `ERR_BLOCKED_BY_CLIENT`; regular-browser behavior is unverified. |
| Formal `DC-017` reviewer membership/access policy | **BLOCKED** | Owner must define and approve reviewer identity, scope, least privilege, purpose, revocation, and audit policy. |
| Multi-page Malayalam layout and repeated watermark | **NOT_RUN** | The visual review covered one page only. |
| Final independent review and closure commit | **NOT_RUN** | Owner review of this Stage 3 documentation is pending; no commit or push has been made. |

## GAP-ANALYSIS RECORDS

[`GAP_REGISTER.csv`](../../gap-analysis/GAP_REGISTER.csv) retains the existing P01–P04 history and the P04 canonical Repomix reference SHA-256 `CAD85859E1E97C74AA71E37C6A9188F86A59974B870E9AF3B7F183EDF6DD3532`. `P04-GAP-002` and `P04-GAP-005` now record the tested P05 disposition, including limits and pending final review.

New P05 records:

| Gap | Status | Disposition |
|---|---|---|
| `P05-GAP-001` | **Open** | Next.js 16 App Router omits explicit PDF `Content-Length`; body bytes and SHA-256 match direct API responses. |
| `P05-GAP-002` | **Open** | Patient document list omits approval/revision number; UI uses an opaque document reference and template version. Owner policy is needed. |
| `P05-GAP-003` | **BLOCKED** | Embedded Chromium blocked `blob:` iframe navigation; regular-browser preview remains unverified; safe PDF download works. |
| `P05-GAP-004` | **NOT_RUN** | Live forced-failure/retry browser click was not exercised. Backend/API SQL verification passed. |
| `P05-GAP-005` | **BLOCKED** | QuestPDF production/commercial use requires owner/legal eligibility confirmation or a commercial license. |

The P05 gap rows leave `tested_commit` and `repomix_hash` empty because this branch is uncommitted and a snapshot cannot contain its own final hash without becoming self-referential. The canonical P05 snapshot checksum is recorded in [`manifest.md`](./manifest.md).

## CUSTOMER VALIDATION QUEUE

[`P05_Business_Questions.md`](../../Customer_Validation_Queue/P05_Business_Questions.md) keeps the absent Set 01/03/04 source documents and S01–S07 fixture guide explicit, and records the unresolved QuestPDF eligibility, locale/layout, supersession/expiry/retention, private-storage encryption/backup/KMS, `DC-017` reviewer access, and multi-page Malayalam decisions. For each undecided area the safe fallback is **NONE** beyond synthetic-only evaluation; no policy or approval is inferred.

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

The three owner preview captures used for Malayalam review were JPEG at 104% zoom. The six PNGs in the repository are separate dentist/patient UI screenshots; they are not represented as the three Malayalam preview captures.

## CONTINUITY

- P04 implementation: `2e01373bd90a94176f5a86e536aabaf769178f90`
- P04 closure: `610975266563d5ca9f0bec1f727e38ed238f0ee7`
- Current branch: `feat/p05-wip`
- Final committed P05 SHA: **PENDING OWNER COMMIT**

Stage 3 is documentation and evidence preparation only. The Compose stack remains available for owner review. No `feat/p04-wip` changes, root `repomix-p04.xml` deletion, commit, or push occurred. Independent review and authorization for any next phase remain explicit.
