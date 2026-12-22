# P05 Business Questions

## Status

The P05 Set 01 scope/traceability, Set 03 guardrails, and Set 04 runbook were not present in the repository when implementation preparation began; the Set 02 phase-feeder source and its decisions are also not evidenced by this validation record. The external S01–S07 fixture guide is missing. This file records open owner decisions; it does not substitute for or invent those source documents. The implementation remains synthetic-only. Engineering review disposition is **P05 — PASS WITH ACCEPTED LIMITATIONS**; P06 (`DC-018`–`DC-020`) AI-Assisted Clinical Documentation is authorized, without authorizing non-synthetic clinical use.

## Owner decisions required before production use

1. **Missing P05 source inputs and fixtures:** provide and approve Set 01 scope/traceability, Set 03 guardrails, Set 04 runbook, and the S01–S07 fixture guide. Confirm any Set 02 feeder decisions before treating this implementation as complete.
2. **Renderer license eligibility:** confirm whether the owning organization qualifies for QuestPDF Community use, or provide a valid commercial license. Until documented, QuestPDF production use is blocked; see [LICENSE_DISPOSITION.md](../evidence/p05/LICENSE_DISPOSITION.md).
3. **Bilingual PDF layout and locales:** decide between one bilingual document and separate locale documents; approve locale selection/defaults, language labels, terminology, pagination/wrapping, professional layout, and a qualified Malayalam visual-review process. The existing `synthetic-en-ml.pdf` is Category A technical Unicode stress-test evidence only. Its illustrative reference words are **not approved clinical terminology**. No render-time auto-translation, LLM editing, or clinical advice may be generated or inferred by the renderer.
4. **Supersession and expiry:** decide whether a previously approved PDF remains downloadable after an amendment, is marked superseded, or is withdrawn; define patient access expiry, retention/deletion, and how any expiry is communicated. Until decided, do not publish superseded documents to patients and do not assume an expiry policy.
5. **Private storage security and operations:** approve encryption at rest, encryption-key ownership/rotation and KMS requirements, private-volume access, backup encryption and restore testing, retention, and recovery controls before non-synthetic use. No public object-storage or share links are in scope.
6. **Formal DC-017 reviewer access policy and approval:** define reviewer membership, roles, least-privilege access, clinic/patient scope, purpose limitation, approval and revocation, audit expectations, and whether reviewer access to generated PDFs is permitted; record formal `DC-017` owner approval. No reviewer access is implied by this implementation.
7. **Clinical release boundary:** confirm that any rollout remains gated on the open P03 clinical-governance questions and the mandatory P04-GAP-002 source-integrity gate.
8. **Professional layout and multi-page Malayalam:** approve a Category B realistic, meaningful bilingual synthetic prescription demo with professional header, body, medication table, and footer. Verify pagination and repeated watermarks on every page, including native Malayalam review. The current owner PASS is limited to Category A technical shaping on a single page; it does not establish language quality or clinical terminology approval.

## Missing source references and requirement dependencies

The repository does not contain the source contents, exact file paths, or approved requirement-to-fixture mapping for the following inputs. The dependency references below identify P05 acceptance claims whose business acceptance cannot be independently traced until the owner supplies and maps the source; they do not assert that the missing materials were reviewed.

| Missing input (reference as requested) | P05 claims requiring an owner-approved traceability mapping |
|---|---|
| **Set 01 — scope/traceability** | `P05-F01`, `P05-F02`, `P05-I01`, `P05-S01`, `P05-U01`, and `P05-A01`; the exact acceptance-criterion mapping is unavailable. |
| **Set 03 — guardrails** | `P05-F01`, `P05-F02`, `P05-S01`, `P05-U01`, and `P05-A01`, including synthetic-only, scope, and prohibited-behavior boundaries; the exact source mapping is unavailable. |
| **Set 04 — runbook** | `P05-I01`, `P05-F02`, `P05-U01`, and operational recovery/qualification represented by `P05-GAP-001` through `P05-GAP-006`; the exact runbook step mapping is unavailable. |
| **S01–S07 fixture guide** | Scenario-level evidence for `P05-F01`, `P05-F02`, `P05-I01`, `P05-S01`, `P05-U01`, and `P05-A01`; the individual S01–S07-to-requirement mapping and fixture definitions are unavailable. No results are attributed to unnamed or unprovided fixtures. |

The owner must provide the authoritative source paths/content and confirm the exact mapping before treating these acceptance claims as business-validated. Do not infer fixture semantics or missing requirements.

## Decision and fallback register

| Decision | Safe fallback | Classification | Dependent gate |
|---|---|---|---|
| Missing Set 01/03/04 and S01–S07 fixture guide | **NONE** — do not infer missing scope, safeguards, runbook, or fixture semantics; remain synthetic-only. | Scope, traceability, and governance | Owner supplies and approves the source sets and fixture guide before P05 acceptance/rollout. |
| QuestPDF `2026.9.2` eligibility | **NONE** — production use is blocked until owner/legal confirms Community eligibility or a suitable commercial license is documented. | Legal/commercial licensing | License disposition approval before any production or commercial rendering. |
| Bilingual `en-ml` versus separate locale PDFs and Category B professional/multi-page layout | **NONE** — Category A is technical Unicode evidence only; no language quality, terminology, or production layout is approved. | Product, localization, and clinical content | Product/clinical owner approves locale policy and professional layout; qualified native Malayalam review verifies pagination and every-page watermarks. |
| Amended/superseded documents, expiry, and retention | **NONE** — do not expose a superseded or unavailable document; do not invent an expiry/retention period. | Patient safety, privacy, and records policy | Owner defines policy and access behavior before non-synthetic use. |
| Private storage encryption, backup, and KMS | **NONE** — private-volume synthetic use only; no public URL or external share, and no production-use assumption. | Security and operations | Security/operations approves at-rest encryption, key/KMS ownership and rotation, encrypted backup, and restore controls. |
| Formal `DC-017` clinical reviewer membership/access | **NONE** — no formal reviewer membership or document access is granted by this phase. | Clinical governance and authorization | Clinical owner defines reviewer eligibility, least privilege, scope, purpose, revocation, and audit policy. |
| Malayalam terminology and language quality | **NONE** — illustrative Category A stress-test text is not approved clinical terminology; no render-time auto-translation or LLM editing. | Localization and clinical safety | Qualified native Malayalam review and formal clinical terminology approval before non-synthetic clinical rollout. |
| P03/P04 clinical rollout boundary | **NONE** — no real clinical rollout or autogenerated advice. | Clinical safety and governance | All outstanding P03/P04 gates and final independent review must be closed first. |

## Scope exclusions

P05 does not authorize live prescription issuance, email or WhatsApp delivery, external file sharing, public storage URLs, or autogenerated clinical advice. Any future change to these exclusions requires explicit owner approval and separate security, privacy, and clinical-governance review.

## Retained validation gates

- Keep `CQ-P04-001` through `CQ-P04-003` in [P04_Business_Questions.md](./P04_Business_Questions.md) outstanding until answered by the owner.
- Keep all outstanding P03 clinical-governance questions as mandatory gates before any non-synthetic rollout.
- `P04-GAP-002` must be resolved and verified before P05 renders or exposes an affected approved prescription document.
