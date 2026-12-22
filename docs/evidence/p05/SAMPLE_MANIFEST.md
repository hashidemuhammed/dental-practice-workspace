# P05 Clean-Target Synthetic PDF Samples

## Category and acceptance boundary

`synthetic-en-ml.pdf` is **Category A — Technical Unicode Regression / Stress-Test Sample**. It demonstrates preservation and technical rendering of synthetic Malayalam Unicode; it is not a realistic bilingual prescription usability sample and does **not** pass Malayalam language quality, clinical terminology, or professional layout acceptance. Illustrative reference terms in the stress-test are not approved clinical terminology.

P05 engineering review disposition is **PASS WITH ACCEPTED LIMITATIONS**. P05-A01's owner-reported visual result is limited to one-page technical glyph shaping. The bounded next refinement is Category B: a realistic, meaningful bilingual synthetic prescription demo with a professional header, body, medication table, and footer; multi-page pagination and every-page watermark verification; and qualified native Malayalam review. Formal clinical terminology approval remains mandatory before any non-synthetic clinical rollout. Do not add render-time auto-translation or LLM editing.

Generated on 2026-12-22 through the live Compose API on the Linux `aspnet:10.0.15` target. Both PDFs use the same immutable approved synthetic snapshot and were copied from the API container's private-document volume. The byte lengths and SHA-256 values match the API download, the SQL document asset metadata, and the copied private-volume files.

| Locale | Sample | Bytes | SHA-256 |
|---|---|---:|---|
| `en` | `samples/synthetic-en.pdf` | 117,934 | `a9891de1bf72bb345de5c63b3c4a2415d2aeab711a4de34a6c34875b4bbda539` |
| `en-ml` | `samples/synthetic-en-ml.pdf` | 212,033 | `155f9d156a82cfb6e54ed90e7f1df967195d47ce53bb2d0877327fbd27a9fcbd` |

The previous bilingual sample's authored Malayalam was already corrupted before rendering. SQL Server stored literal `?` code points (`UNICODE(...) = 63`) in the source revision and approval snapshot; all inspected text columns were `nvarchar`, and no lossy database mapping or backend text encoding was found. The Stage 1b PowerShell-to-Python stdin pipeline used `$OutputEncoding` code page 20127 (US-ASCII), while the console itself was UTF-8. This converted the request text before it reached the API.

The replacement synthetic encounter was submitted by a standalone UTF-8 Python file, not through PowerShell stdin. SQL verification before rendering found Malayalam code points and zero question-mark replacements in all source fields and the approval snapshot: Findings 693, PatientInstructions 616, ClinicianNotes 83, SyntheticMedicationName 83, Dose 2, Frequency 2, Duration 2, Route 2, LineInstructions 77, and ContentSnapshotJson 1,560. The medication-line table is `ClinicianMedicationLines` (not `PrescriptionLines`). Approval snapshot serialization now preserves Basic Latin and Malayalam code points literally; the snapshot remains UTF-8-digested and is not returned by document status endpoints.

Both locales reached `Ready`. Direct API and Next.js proxy downloads returned `200`, `application/pdf`, `Cache-Control: no-store`, `X-Content-Type-Options: nosniff`, attachment disposition, and valid `%PDF-` bytes. Direct/proxy bytes and SHA-256 matched; the bytes were also matched to the API container's private-document volume. The Next.js response did not preserve `Content-Length`; the byte count was verified from the downloaded response. Patient self-scope proxy status/download checks succeeded.

**P05-A01 Category A technical shaping: `PASS` (owner visual review of the one-page stress-test only).** The owner inspected the regenerated, single-page `synthetic-en-ml.pdf` using three JPEG preview screenshots (top, middle, and bottom) at 104% zoom. The owner confirmed clean conjuncts (`സ്ത്രം`, `ക്ഷ`, `ന്ത`, `ക്ക`, `ള്ള`), vowel signs (`കി` through `കോ`), chillu letters (`ൺ` through `ൾ`), mixed English/Malayalam lines, numerals `1234567890`, wrapping, top and bottom `SYNTHETIC ONLY — NOT FOR CLINICAL USE` watermarks, and approval reference `66179062c9b3494bb92d426a51b40320`, with zero `?` or missing glyphs. This result is not a language-quality or clinical-terminology PASS.

Limits: this review covers only the Category A single-page sample; multi-page pagination and watermark repetition have not been visually tested. The three preview screenshots are owner review evidence; the six PNGs in `screenshots/` are separately inventoried in `manifest.md`. Formal `DC-017` clinical reviewer sign-off and Malayalam terminology approval remain open. This visual result does not approve QuestPDF production licensing. No `pdftotext`, `pdftoppm`, or `pdfinfo` tool was available locally or in the running containers; the shaping result above is the owner's reported visual inspection, not a text-extraction result.

The evidence publication commit adds both PDFs and all six UI PNGs under `docs/evidence/p05/`. The immutable implementation reference is [commit `3dec8f74556986fb40af6b7733c7f8917a58bb89`](https://github.com/hashidemuhammed/dental-practice-workspace/commit/3dec8f74556986fb40af6b7733c7f8917a58bb89); the sample media are published separately from that pinned implementation commit.
