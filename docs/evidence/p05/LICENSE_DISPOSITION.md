# P05 PDF and Font License Disposition

## Decision

QuestPDF is included for synthetic-only implementation and evaluation. **Production use is blocked** until the owning organization confirms Community eligibility or obtains a valid commercial license. This repository does not establish that the owner meets the published eligibility criteria. Do not treat package installation, this implementation, or synthetic test output as evidence of production licensing.

## QuestPDF package

- NuGet package: `QuestPDF` `2026.9.2`
- License file source: the locally restored NuGet package cache, package-relative path `questpdf/2026.9.2/LICENSE.md`
- NuGet lock content hash: `Nc7nvV/CmL/lonuw1mTQbiETfU7EZoM2kZ9YRgdbC5VivVjxsMHPJ18g4t5FMx/jUGh6XpJXFfW1rFWvAYOeTg==`
- License file: package `LICENSE.md`, SHA-256 `6018E7E0194D05979A0FFA0FA26294B72C007A824B2EDFC86ED651453D747D64`
- License type: QuestPDF License v3.0, effective July 6, 2026; source-available, not an OSI-approved open-source license.
- License source: [QuestPDF package description](https://www.nuget.org/packages/QuestPDF/2026.9.2) and the license bundled in the exact restored package.

The hash above was recomputed from the locally restored `2026.9.2` package's `LICENSE.md`. The license grants Community use only to listed eligible users/entities and excludes certain categories, including publicly traded companies and public-sector entities (subject to the license's stated exceptions). The package also provides a paid-license path and a limited evaluation category. **Eligibility is not established: production use requires explicit owner/legal confirmation of Community eligibility or evidence of a suitable commercial license.** Until then, treat this dependency as evaluation-only and production-ineligible.

The restored package includes Linux native Skia and QPDF assets and third-party notices. The deployment image must retain and satisfy those notices; package inclusion alone does not establish that all clean-Linux native dependencies or Malayalam shaping requirements are met.

## Bundled fonts

Both font families below were downloaded from Google Fonts repository commit `ba5b6e57f9ba58c967fbe54dafb5eaa12fcc77c9`. The font binaries, OFL license texts, and upstream metadata are retained together in `src/DentalPractice.Infrastructure/Fonts/`.

| Asset | Bytes | SHA-256 | License |
|---|---:|---|---|
| `NotoSansMalayalam.ttf` | 504,204 | `312E0E7C3CC15FA09EB42A8F749EEB246B593ED420E3C81AAFE8D910C3A6FB56` | SIL Open Font License 1.1; see `NotoSansMalayalam-OFL.txt` |
| `NotoSans.ttf` | 2,049,096 | `BFB7BB691513F12E734DC346C03A03F784912432D7E3FA8E56EFCF906FE86B3D` | SIL Open Font License 1.1; see `NotoSans-OFL.txt` |

The exact local license-text files are also checked:

| License text | License version | Bytes | SHA-256 |
|---|---:|---:|---|
| `src/DentalPractice.Infrastructure/Fonts/NotoSansMalayalam-OFL.txt` | SIL OFL 1.1 | 4,385 | `1DF18163A0BF60F02131401BA1609DF90051F40C4047684DDA1C8A2E9586F7F2` |
| `src/DentalPractice.Infrastructure/Fonts/NotoSans-OFL.txt` | SIL OFL 1.1 | 4,396 | `CEE9892F9F0CC8FE882C9E9537EE6A89621D86EE7CEAF70B02E2B2B1C25C061A` |

These are variable font files. Their inclusion does not by itself prove correct Malayalam shaping in the deployed PDF renderer. The clean Linux Docker rendering gate must verify representative Malayalam conjuncts, combining marks, punctuation, and mixed-script runs. If shaping, glyph coverage, embedding, or output correctness fails, block rendering and evaluate a renderer with verified shaping support; do not silently substitute glyphs or emit a malformed PDF.

## Required approvals and evidence

- Owner/legal: record Community eligibility or commercial license evidence before production.
- Engineering: record clean Linux container results for font load, shaping, PDF validity, and private storage behavior before enabling production rendering.
- Product/clinical owner: approve bilingual template content and superseded-document/expiry handling separately.
