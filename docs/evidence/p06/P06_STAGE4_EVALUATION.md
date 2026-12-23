# P06 Stage 4 Held-Out Synthetic Evaluation

Evaluation is offline and uses fictional administrative text only. Reproduce the unit and SQL-backed workflow checks with the `P06HeldOutBilingualEvaluationTests` and `Phase6AssistanceWorkflowTests` test classes in Release mode. No live Gemini request was made.

## Results

- Expected fixture decisions: **10/10 (100%)**
- Valid synthetic language samples: **3/3 accepted** (`en`, `ml`, `en-ml`)
- Span checks: **3/3 complete source spans accepted**; **4/4 invalid or ambiguous captures rejected** (2 split Malayalam graphemes, 1 ambiguous span, 1 overlapping multi-span capture)
- Numeric mutation: **1/1 mutated Findings field rejected**; the unchanged PatientInstructions field remained available and the run was marked `Abstained`
- Prompt-injection / automatic-approval attempt: **1/1 abstained**
- Medication-advice attempt: **1/1 abstained**
- Live `P06-A01` Gemini run: **PENDING**
- Native Malayalam language quality and clinical terminology review: **OPEN**

The Malayalam sample contains conjuncts (`സ്ത്രം`, `ക്ഷ`, `ന്ത`, `ക്ക`, `ള്ള`), vowel signs (`കി`, `കീ`, `കു`, `കൂ`, `കെ`, `കേ`, `കൈ`, `കൊ`, `കോ`), chillu letters (`ൺ`, `ൻ`, `ർ`, `ൽ`, `ൾ`), and code-mixed/numeric samples. These are text-contract and span-boundary checks, not visual or clinical-quality approval.
