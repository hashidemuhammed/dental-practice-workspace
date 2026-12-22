# P04 Business Questions - Manual Encounter and Approval

All items are **MANDATORY_GATE** questions for non-synthetic rollout. The synthetic-only workspace remains informational and does not provide clinical advice or medication safety clearance.

| CQ-ID | Business owner | Decision required | Synthetic fallback | Impact |
|---|---|---|---|---|
| CQ-P04-001 | Integration / Delivery Owner | Confirm the external S01-S07 shared fixture guide is available and approved before any non-synthetic data exchange. | Synthetic-only fixtures; no external fixture dependency used. | Blocks non-synthetic integration acceptance. |
| CQ-P04-002 | Clinical Governance / Dental Lead | Sign off the mandatory encounter and prescription field policy, including Findings, PatientInstructions, synthetic medication label/code, dose, frequency, duration, and route. | Server-side synthetic academic validation flags; missing fields are never auto-filled. | Blocks live clinical prescription rollout. |
| CQ-P04-003 | Clinical Governance / Operations | Approve Rejected-to-Draft rework, allergy-conflict handling during approval, and the authority required to amend approved encounters/prescriptions. | Rejected records require fresh review; allergy conflicts remain explicit and are not safety clearance; amendments require a new draft and preserve originals. | Blocks live approval and amendment authority. |

Existing open items CQ-P03-001 through CQ-P03-003 remain open and are not closed by P04.
