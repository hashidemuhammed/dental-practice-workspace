# P05 Evidence and Snapshot Manifest

Generated on 2026-12-22 for owner review on branch `feat/p05-wip`. All hashes below are SHA-256 over the exact stored bytes; Repomix's text archive is LF-normalized.

## Canonical Repomix snapshot

| Artifact | Provenance | Bytes | CRLF | LF | SHA-256 |
|---|---|---:|---:|---:|---|
| [`repomix-p05.xml`](repomix-p05.xml) | Repomix v1.19.0; 139 files; P04-style evidence/archive-free exclusion policy; UTF-8 without BOM, LF-normalized | 1,726,852 | 0 | 36,128 | `7FFD271FE870A638A28183E7DAB8648AEB02B5B7815973FEBC254E914E58B308` |

The output is a source snapshot, not a release artifact. `docs/evidence/**` is excluded to match the P04 safe archive policy; P05 completion, license, sample, and screenshot evidence remains separately available in this directory. The root [`repomix-p04.xml`](../../../repomix-p04.xml) was neither deleted nor modified.

### Explicit exclusions

The Repomix run excluded the following paths/patterns:

- `.git/**`
- `**/node_modules/**`
- `**/.next/**`
- `**/bin/**`
- `**/obj/**`
- `.env*` and `**/.env*`
- `**/*.ttf`
- `repomix-*.xml` and `**/repomix-*.xml`
- `**/*Repomix*.xml`
- `**/repomix-*.xml.sha256`
- `handoff/Dental_Workspace_P00_Repomix.xml` (legacy archive whose name does not match `repomix-*.xml`)
- `docs/evidence/**`, including `docs/evidence/p05/samples/*.pdf` and `docs/evidence/p05/screenshots/*.png`

Repomix's built-in security check reported **No suspicious files detected**. A path scan of all 139 embedded `<file path="…">` entries found **0** forbidden archive, `.env`, build-output, font-binary, PDF, screenshot, or temporary diagnostic script paths. A local high-confidence secret-pattern scan over this archive and `git diff` reported **HITS=0**. The temporary `scripts/p05-diag.sql` and `scripts/p05-utf8-verification.py` files are absent.

## P05 evidence inventory

| Artifact | Bytes | SHA-256 |
|---|---:|---|
| [`LICENSE_DISPOSITION.md`](LICENSE_DISPOSITION.md) | 4,060 | `C16A50BE00CA058F00B9881776349ACDBF72576E16ECB6AFC8DFB155C7D9F7D8` |
| [`SAMPLE_MANIFEST.md`](SAMPLE_MANIFEST.md) | 3,724 | `6D396CBD9B6476478A52A3CF77CEA2E73B70861171C9688DFB68AE3519EC0CE6` |
| [`COMPLETION.md`](COMPLETION.md) | 9,445 | `CA04CB158C484D8CB1D46CF52886E3FC1A72537E26AB86C84F38BD9AC1535C50` |
| [`P05_Business_Questions.md`](../../Customer_Validation_Queue/P05_Business_Questions.md) | 5,602 | `1D051F56A20989A08AB52B53565933AB047E1FF7E3AC15786077E282AB28A969` |
| [`synthetic-en.pdf`](samples/synthetic-en.pdf) | 117,934 | `A9891DE1BF72BB345DE5C63B3C4A2415D2AEAB711A4DE34A6C34875B4BBDA539` |
| [`synthetic-en-ml.pdf`](samples/synthetic-en-ml.pdf) | 212,033 | `155F9D156A82CFB6E54ED90E7F1DF967195D47CE53BB2D0877327FBD27A9FCBD` |
| [`dentist-desktop.png`](screenshots/dentist-desktop.png) | 29,577 | `E1F1BD6A67F4E93388E76C149036BB1FDCA073E247C421CB338EB9B0F28605D4` |
| [`dentist-mobile-390.png`](screenshots/dentist-mobile-390.png) | 429,523 | `CF94259BE2704FE677EBA44C9046EC04DAAC3BA98D6B1A2A14CFA76B903A6E35` |
| [`patient-desktop.png`](screenshots/patient-desktop.png) | 46,605 | `574B342A27966646639EBD8ECB596A022C36E3ED17924601D62B9E0FE952F47E` |
| [`patient-empty-mobile.png`](screenshots/patient-empty-mobile.png) | 35,172 | `4A09EE6C44353BC3050CBD91C85CD3C9D6D3B9593531715902DF44F81F50D480` |
| [`patient-expired-session.png`](screenshots/patient-expired-session.png) | 18,993 | `18B09F5054D1BE389CF7734EFFB9BD0EAA65F3E90EBCB09CE1BFBEBB12598C5C` |
| [`patient-mobile-390.png`](screenshots/patient-mobile-390.png) | 37,367 | `578627331EDC2955F72C27C18FE8C1A4E044F9566CE8870561EE1D6D825E648F` |

The regenerated PDFs were copied from the API container's private-document volume and matched byte-for-byte with direct API and Next.js proxy downloads. Owner-reported visual Malayalam review is recorded in `SAMPLE_MANIFEST.md`; this manifest does not claim independent visual or license approval.

## Validation notes

- The GAP Register retains the P04 canonical reference `CAD85859E1E97C74AA71E37C6A9188F86A59974B870E9AF3B7F183EDF6DD3532`; no stale `B552...` P04 reference remains.
- The full 37-test real-SQL Release suite passed after the `ContentSnapshotJson` serializer adjustment.
- Compose `db`/`api`/`web` were healthy and `migrate` exited `0`. Stage 2 smoke, web typecheck/build, and proxy authorization checks were previously verified; they were not rerun for this documentation-only stage.
- The Next.js download response omitted `Content-Length`; the direct/proxy PDF bodies and SHA-256 values matched.
- Formal `DC-017` reviewer sign-off, QuestPDF production licensing, forced-failure browser retry, regular-browser `blob:` preview, and multi-page visual review remain open or untested as stated in `COMPLETION.md`.
