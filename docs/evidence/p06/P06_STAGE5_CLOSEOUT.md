# P06 Stage 5 Closeout

## Offline fixture browser verification

- **Date:** 2026-12-23
- **URL:** `http://127.0.0.1:3000`
- **Mode:** offline `fixture` provider; no live Gemini request
- **Clinic:** Synthetic clinic A (`CLINIC-A`)
- **Patient:** `CHART-A-0001` — Samira Vance (synthetic)
- **Assistance profile:** Provider `fixture`; Policy `p06-v1`; Configuration `Configured`; Medication literal transfer `Disabled`; Model `deterministic-fixture-v1`; UI timeout `30s`; input/output limits `4000/6000` characters; runs per encounter `10`

### Approved encounter lock

**PASS.** With Saved source revision 1, language `en-ml`, and source confirmation checked, `Run Clerical Wording` was blocked. The UI showed:

> The saved source changed; no assistance fields were applied. Review local edits before reloading.

The backend returns HTTP 409 `encounter_version_stale` when the encounter is Approved or its version no longer matches. It returns HTTP 409 `assistance_source_stale` when the selected revision is no longer latest or is itself Approved. The endpoint emits the error code as JSON; the proxy preserves the status and safe error code. The UI uses the same stale-source message for either 409. No fields were transferred.

### Amendment and approval immutability

**PASS.** `Amend Approved` with reason `Synthetic Stage 5 UI check` created `Revision 2 | Draft | 8657cecead43` and retained:

- `Revision 1 | Approved | bf0dd20193d5`
- `Immutable Approval | Hash bf0dd20193d5`
- `Amendment d15676dc → 7d39406f`
- `Approval 75fe5e39 · Revision 1` marked `Superseded`

### Clerical wording review

**PASS.** On Saved source revision 2 in `en-ml`, `Run Clerical Wording` completed in **261 ms**. The review showed “Review every proposed field; nothing has been applied.” `PatientInstructions` was not selected, `Apply Selected Fields` was disabled, and `Reject Run` was enabled. Highlighted provenance showed `Findings, code points [0, 1581]` and `PatientInstructions, code points [1582, 3004]`. Manual prescription placeholders remained unchanged: `SYN-UNICODE-001`, `Synthetic-only | കി 1234567890`.

### Session expiry and rejection

**PASS.** After the session expired at 13:20, the action failed closed with:

> Assistance request failed (unauthorized). Manual P04 workflows remain available.

The proposal was not falsely cleared. After session refresh at 13:24, `Reject Run` succeeded and showed:

> Assistance proposal rejected. No authoritative fields were changed.

### Literal capture

**PASS.** On Saved source revision 2 in `en-ml`, `Run Literal Capture` completed in **20 ms**. `PatientInstructions` remained unselected. Highlighted provenance showed `Findings, code points [0, 1581]` and `PatientInstructions, code points [1582, 3004]`. Prescription placeholder inputs were below the captured scroll viewport during this run.

### Malayalam and role-gating checks

- **Malayalam Unicode and contrast: PASS.** Conjuncts (`സ്ത്രം`, `ക്ഷ`, `ന്ത`, `ക്ക`, `ള്ള`), vowel signs (`കി`, `കീ`, `കു`, `കൂ`, `കെ`, `കേ`, `കൈ`, `കൊ`, `കോ`), chillu letters (`ൺ`, `ൻ`, `ർ`, `ൽ`, `ൾ`), mixed `English + മലയാളം`, and digits `1234567890` rendered without clipping in the textareas and yellow provenance highlights.
- **Non-dentist gating: PASS.** For Riley Brooks (`reception.clinica`, `Receptionist | CLINIC-A`), only public discovery and operational reception views rendered. Manual Encounter Workspace, Dentist-only assistance, allergy/clinical notes, and prescription UI were hidden.

## Non-blocking UX notes

No security issues were identified in these browser checks.

1. `DentistAssistancePanel.tsx` displays the same generic stale-source message for both `encounter_version_stale` and `assistance_source_stale` HTTP 409 responses.
2. “Review every proposed field; nothing has been applied.” appears twice during a successful run review: in the banner above the run card and inside the `Run review: Succeeded` card.
3. Prescription placeholder inputs appeared empty after the 13:24 session refresh, likely because their form state reset. `Save Draft Prescription` was not clicked.
4. **Timeout display/configuration difference:** `compose.yaml` defaults `GEMINI_TIMEOUT_SECONDS` to **15s** for both API and web; `.env.example` and the API options fallback also use **15s**. The fixture profile is seeded with `TimeoutSeconds = 30`, which the fixture resolver returns to the status UI, hence the observed **30s** header. Comparing the Compose default with the UI header, the displayed value is **15s higher**. Separately, the web proxy's assistance execution timeout defaults to `15s + 5s = 20s`, which is **10s shorter** than the fixture profile timeout displayed in the header. The local `.env` was not read; an override may change the Compose default.

## P06-A01 status

**PENDING.** Only offline `fixture` mode was verified. No live Gemini verification was performed.
