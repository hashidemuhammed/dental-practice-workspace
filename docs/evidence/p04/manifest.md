# P04 Evidence Manifest

All hashes below are uppercase SHA-256 values computed over raw file bytes. `LF` counts standalone LF bytes (not the LF byte in a CRLF pair).

| Artifact | Provenance | Bytes | CRLF | LF | SHA-256 |
|---|---|---:|---:|---:|---|
| [`repomix-p04.xml`](repomix-p04.xml) | Canonical clean archive-free snapshot; Repomix v1.19.0, 120 files; LF-normalized | 1,271,197 | 0 | 30,252 | `CAD85859E1E97C74AA71E37C6A9188F86A59974B870E9AF3B7F183EDF6DD3532` |
| Root `repomix-p04.xml` | Committed Git blob at `2e01373bd90a94176f5a86e536aabaf769178f90:repomix-p04.xml` | 3,789,324 | 0 | 94,484 | `DE61833B21CBB7AE6E6FE5DF26756959AE9AC42CF47F37153B0C4954AF04690F` |
| Root `repomix-p04.xml` | Current working-tree bytes; reconciles to the committed blob after CRLF-to-LF normalization | 3,865,413 | 76,089 | 18,395 | `F482223BD1C12D3CC9380C355DE7B9F407088708E285DE9EB951F3C52CC16089` |
| Previously submitted root snapshot | Submitted record: 3,865,413 bytes, 135 files | 3,865,413 | 76,089 | 18,395 | `F482223BD1C12D3CC9380C355DE7B9F407088708E285DE9EB951F3C52CC16089` |

## Root archive reconciliation

`git ls-files --eol repomix-p04.xml` reports `i/lf w/mixed attr/`. `.gitattributes` applies `-text` to `docs/evidence/**` but specifies no root-archive rule; the active Git configuration has `core.autocrlf=true`. Normalizing CRLF pairs in the working-tree root archive to LF yields bytes identical to the committed blob. The size difference (`76,089` bytes) and hash mismatch are therefore entirely explained by line-ending conversion. The embedded historical archives occur in both representations and did not cause a content difference.

The committed root archive includes these historical Repomix archives:

- `docs/evidence/p03/repomix-p03.xml`
- `docs/evidence/p02/repomix-p02.xml`
- `docs/evidence/p01/repomix-p01.xml`
- `docs/evidence/p00/repomix-p00-v2.xml`
- `handoff/repomix-p01.xml`
- `handoff/repomix-p00-v2.xml`
- `handoff/Dental_Workspace_P00_Repomix.xml`

It also embeds prior evidence completion documents and checksum files under `docs/evidence/p00/` through `p03/`. The committed root archive is preserved for traceability and is superseded for canonical source/evidence packaging by the clean P04 snapshot above.

## Clean snapshot generation and checks

The supplied Repomix ignore list initially left `handoff/Dental_Workspace_P00_Repomix.xml` in the archive because its name does not match `handoff/repomix-*.xml`. The snapshot was regenerated with that specific legacy archive excluded as well. Repomix reported **120 files** and **“No suspicious files detected.”** A scan of all generated XML `<file path="…">` entries found no `repomix-*.xml` files and no `docs/evidence/` files. The archive was subsequently normalized from CRLF to LF without changing any other bytes; Git's filtered and `--no-filters` object hashes both equal `97e37d8bb360c5ad4953c463781b85771c91f4c4`, confirming the committed blob will contain the exact manifested bytes.
