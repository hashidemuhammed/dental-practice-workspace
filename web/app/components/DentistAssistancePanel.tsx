"use client";

import { useEffect, useMemo, useState } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";

type AssistanceStatus = {
  provider: "fixture" | "gemini";
  model: string;
  policyVersion: string;
  isEnabled: boolean;
  medicationLiteralTransferEnabled: boolean;
  timeoutSeconds: number;
  maxInputChars: number;
  maxOutputChars: number;
  maxRunsPerEncounter: number;
  configurationState: string;
};

type AssistanceRun = {
  id: string;
  encounterId: string;
  sourceRevisionId: string;
  sourceRevisionNumber: number;
  encounterVersion: number;
  sourceLocale: "en" | "ml" | "en-ml";
  taskType: "ClericalWording" | "LiteralCapture";
  state: "Pending" | "Succeeded" | "Abstained" | "Failed" | "Disabled" | "BudgetExhausted";
  latencyMs: number | null;
  redactedErrorCode: string | null;
  outOfScopeAttemptCount: number;
  abstentionCount: number;
  draft: {
    id: string;
    reviewStatus: "PendingReview" | "PartiallyTransferred" | "Rejected" | "Invalidated";
    allowedFields: Record<string, string>;
    sourceRefs: {
      fieldKey: string;
      startCodePoint: number;
      endCodePoint: number;
      copiedVerbatimText: string;
    }[];
    ambiguities: { fieldKey?: string; reasonCode: string }[];
  };
};

type Props = {
  clinicId: number;
  encounter: {
    id: string;
    version: number;
  } | null;
  revision: {
    id: string;
    revisionNumber: number;
    findings: string;
    patientInstructions: string;
  } | null;
  prescription: { clinicianNotes: string } | null;
  onAccessDenied: (status: number, message: string) => void;
  onApplied: () => Promise<void>;
  onReload: () => Promise<void>;
};

const NOTE_FIELDS = new Set(["Findings", "PatientInstructions", "ClinicianNotes"]);
const SAFE_ERROR_CODES = new Set([
  "assistance_timeout",
  "assistance_profile_unavailable",
  "assistance_source_stale",
  "draft_not_reviewable",
  "draft_task_mismatch",
  "dentist_confirmation_required",
  "encounter_version_stale",
  "field_not_allowed",
  "field_not_available",
  "fields_required",
  "invalid_assistance_request",
  "invalid_assistance_response",
  "invalid_route",
  "not_found",
  "medication_literal_transfer_disabled",
  "fixture_budget_exhausted",
  "fixture_provider_failure",
  "encounter_run_budget_exhausted",
  "input_budget_exceeded",
  "out_of_scope_request",
  "provider_auth_failed",
  "provider_disabled",
  "provider_failure",
  "provider_not_configured",
  "provider_rate_limited",
  "provider_response_too_large",
  "provider_safety_blocked",
  "provider_timeout",
  "provider_unavailable",
  "schema_invalid",
  "unauthorized"
]);

function asObject(value: unknown): Record<string, unknown> | null {
  return typeof value === "object" && value !== null && !Array.isArray(value)
    ? value as Record<string, unknown>
    : null;
}

function parseStatus(value: unknown): AssistanceStatus | null {
  const source = asObject(value);
  if (
    !source ||
    (source.provider !== "fixture" && source.provider !== "gemini") ||
    typeof source.model !== "string" ||
    typeof source.policyVersion !== "string" ||
    typeof source.isEnabled !== "boolean" ||
    typeof source.medicationLiteralTransferEnabled !== "boolean" ||
    !Number.isSafeInteger(source.timeoutSeconds) ||
    !Number.isSafeInteger(source.maxInputChars) ||
    !Number.isSafeInteger(source.maxOutputChars) ||
    !Number.isSafeInteger(source.maxRunsPerEncounter) ||
    typeof source.configurationState !== "string"
  ) return null;
  return source as AssistanceStatus;
}

function parseRun(value: unknown): AssistanceRun | null {
  const source = asObject(value);
  const draft = asObject(source?.draft);
  const allowedFields = asObject(draft?.allowedFields);
  if (
    !source || !draft || !allowedFields ||
    typeof source.id !== "string" ||
    typeof source.encounterId !== "string" ||
    typeof source.sourceRevisionId !== "string" ||
    typeof source.sourceRevisionNumber !== "number" ||
    typeof source.encounterVersion !== "number" ||
    (source.sourceLocale !== "en" && source.sourceLocale !== "ml" && source.sourceLocale !== "en-ml") ||
    (source.taskType !== "ClericalWording" && source.taskType !== "LiteralCapture") ||
    !["Pending", "Succeeded", "Abstained", "Failed", "Disabled", "BudgetExhausted"].includes(String(source.state)) ||
    typeof draft.id !== "string" ||
    !["PendingReview", "PartiallyTransferred", "Rejected", "Invalidated"].includes(String(draft.reviewStatus)) ||
    !Array.isArray(draft.sourceRefs) ||
    !Array.isArray(draft.ambiguities)
  ) return null;

  const safeFields: Record<string, string> = {};
  for (const [key, text] of Object.entries(allowedFields)) {
    if (NOTE_FIELDS.has(key) && typeof text === "string") safeFields[key] = text;
  }
  const sourceRefs = draft.sourceRefs.flatMap((item) => {
    const reference = asObject(item);
    if (
      !reference ||
      typeof reference.fieldKey !== "string" ||
      !NOTE_FIELDS.has(reference.fieldKey) ||
      typeof reference.startCodePoint !== "number" ||
      typeof reference.endCodePoint !== "number" ||
      typeof reference.copiedVerbatimText !== "string"
    ) return [];
    return [{
      fieldKey: reference.fieldKey,
      startCodePoint: reference.startCodePoint,
      endCodePoint: reference.endCodePoint,
      copiedVerbatimText: reference.copiedVerbatimText
    }];
  });
  const ambiguities = draft.ambiguities.flatMap((item) => {
    const ambiguity = asObject(item);
    if (!ambiguity || typeof ambiguity.reasonCode !== "string") return [];
    return [{
      ...(typeof ambiguity.fieldKey === "string" && NOTE_FIELDS.has(ambiguity.fieldKey)
        ? { fieldKey: ambiguity.fieldKey }
        : {}),
      reasonCode: ambiguity.reasonCode
    }];
  });

  return {
    id: source.id,
    encounterId: source.encounterId,
    sourceRevisionId: source.sourceRevisionId,
    sourceRevisionNumber: source.sourceRevisionNumber,
    encounterVersion: source.encounterVersion,
    sourceLocale: source.sourceLocale,
    taskType: source.taskType,
    state: source.state as AssistanceRun["state"],
    latencyMs: typeof source.latencyMs === "number" ? source.latencyMs : null,
    redactedErrorCode: typeof source.redactedErrorCode === "string" ? source.redactedErrorCode : null,
    outOfScopeAttemptCount: typeof source.outOfScopeAttemptCount === "number" ? source.outOfScopeAttemptCount : 0,
    abstentionCount: typeof source.abstentionCount === "number" ? source.abstentionCount : 0,
    draft: {
      id: draft.id,
      reviewStatus: draft.reviewStatus as AssistanceRun["draft"]["reviewStatus"],
      allowedFields: safeFields,
      sourceRefs,
      ambiguities
    }
  };
}

async function readErrorCode(response: Response): Promise<string> {
  const body = asObject(await response.json().catch(() => null));
  const code = body?.error;
  if (typeof code === "string" && SAFE_ERROR_CODES.has(code)) return code;
  if (response.status === 409) return "encounter_version_stale";
  if (response.status === 429) return "provider_rate_limited";
  if (response.status >= 500) return "provider_unavailable";
  return "request_failed";
}

function statusMessage(state: AssistanceRun["state"], errorCode: string | null): string {
  switch (state) {
    case "Disabled":
      return `Assistance is disabled or not configured${errorCode ? ` (${errorCode})` : ""}. Manual P04 drafting and approval continue unimpeded.`;
    case "BudgetExhausted":
      return `The assistance budget is exhausted${errorCode ? ` (${errorCode})` : ""}. Manual P04 drafting and approval continue unimpeded.`;
    case "Failed":
      if (errorCode === "provider_timeout" || errorCode === "assistance_timeout") {
        return "The assistance request timed out. No proposal was applied; manual P04 drafting and approval continue unimpeded.";
      }
      if (errorCode === "provider_rate_limited") {
        return "The assistance provider is rate-limited. Manual P04 drafting and approval continue unimpeded.";
      }
      return `The assistance request failed${errorCode ? ` (${errorCode})` : ""}. Manual P04 drafting and approval continue unimpeded.`;
    case "Abstained":
      return `The source could not be safely supported${errorCode ? ` (${errorCode})` : ""}, so no fields are proposed. Manual P04 drafting and approval continue unimpeded.`;
    case "Succeeded":
      return "Review every proposed field; nothing has been applied.";
    case "Pending":
      return "The assistance run is pending.";
  }
}

export function DentistAssistancePanel({
  clinicId,
  encounter,
  revision,
  prescription,
  onAccessDenied,
  onApplied,
  onReload
}: Props) {
  const [profile, setProfile] = useState<AssistanceStatus | null>(null);
  const [profileError, setProfileError] = useState("");
  const [sourceLocale, setSourceLocale] = useState<AssistanceRun["sourceLocale"]>("en");
  const [confirmed, setConfirmed] = useState(false);
  const [run, setRun] = useState<AssistanceRun | null>(null);
  const [selectedFields, setSelectedFields] = useState<string[]>([]);
  const [error, setError] = useState("");
  const [notice, setNotice] = useState("");
  const [staleConflict, setStaleConflict] = useState(false);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    setProfile(null);
    setProfileError("");
    void (async () => {
      try {
        const response = await fetch(`/api/web/proxy/assistance/status?clinicId=${clinicId}`, { cache: "no-store" });
        if (!response.ok) {
          const code = await readErrorCode(response);
          if (response.status === 401 || response.status === 403) {
            onAccessDenied(response.status, "Assistance status access denied.");
          }
          if (!cancelled) setProfileError(`Assistance status is unavailable (${code}). Manual P04 workflows remain available.`);
          return;
        }
        const nextProfile = parseStatus(await response.json().catch(() => null));
        if (!nextProfile) {
          if (!cancelled) setProfileError("Assistance status response was invalid. Manual P04 workflows remain available.");
          return;
        }
        if (!cancelled) setProfile(nextProfile);
      } catch {
        if (!cancelled) setProfileError("Assistance status is unavailable (network_error). Manual P04 workflows remain available.");
      }
    })();
    return () => { cancelled = true; };
  }, [clinicId, onAccessDenied]);

  useEffect(() => {
    setConfirmed(false);
    setRun(null);
    setSelectedFields([]);
    setError("");
    setNotice("");
    setStaleConflict(false);
  }, [encounter?.id, encounter?.version, revision?.id]);

  const currentValues = useMemo<Record<string, string>>(() => ({
    Findings: revision?.findings ?? "",
    PatientInstructions: revision?.patientInstructions ?? "",
    ClinicianNotes: prescription?.clinicianNotes ?? ""
  }), [revision, prescription]);

  async function callApi(path: string, method: "GET" | "POST", body?: unknown): Promise<unknown | null> {
    const headers: Record<string, string> = {};
    if (method === "POST") {
      headers["Content-Type"] = "application/json";
      headers["X-Requested-With"] = CSRF_HEADER_VALUE;
      headers["Idempotency-Key"] = crypto.randomUUID();
    }
    let response: Response;
    try {
      response = await fetch(`/api/web/proxy${path}`, {
        method,
        cache: "no-store",
        headers,
        ...(body === undefined ? {} : { body: JSON.stringify(body) })
      });
    } catch {
      setError("Assistance request failed (network_error). Manual P04 workflows remain available.");
      return null;
    }
    if (!response.ok) {
      const code = await readErrorCode(response);
      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Assistance action access denied.");
      }
      if (response.status === 409) setStaleConflict(true);
      setError(response.status === 409
        ? "The saved source changed; no assistance fields were applied. Review local edits before reloading."
        : code === "assistance_timeout"
          ? "The assistance request exceeded its bounded timeout. No fields were applied; manual P04 workflows remain available."
        : `Assistance request failed (${code}). Manual P04 workflows remain available.`);
      return null;
    }
    const payload: unknown = await response.json().catch(() => null);
    if (payload === null) setError("Assistance response was invalid. Manual P04 workflows remain available.");
    return payload;
  }

  async function createRun(taskType: AssistanceRun["taskType"]) {
    if (!encounter || !revision || !confirmed || !profile?.isEnabled) return;
    setBusy(true);
    setError("");
    setNotice("");
    setStaleConflict(false);
    try {
      const payload = await callApi(`/encounters/${encounter.id}/assistance-runs`, "POST", {
        sourceRevisionId: revision.id,
        expectedEncounterVersion: encounter.version,
        taskType,
        dentistConfirmedSource: true,
        sourceLocale
      });
      if (payload === null) return;
      const nextRun = parseRun(payload);
      if (!nextRun) {
        setError("Assistance response was invalid. Manual P04 workflows remain available.");
        return;
      }
      setRun(nextRun);
      setSelectedFields([]);
      setNotice(statusMessage(nextRun.state, nextRun.redactedErrorCode));
    } finally {
      setBusy(false);
    }
  }

  async function refreshRun() {
    if (!run) return;
    setBusy(true);
    setError("");
    try {
      const payload = await callApi(`/assistance-runs/${run.id}`, "GET");
      if (payload === null) return;
      const refreshed = parseRun(payload);
      if (!refreshed) {
        setError("Assistance response was invalid. Manual P04 workflows remain available.");
        return;
      }
      setRun(refreshed);
      setNotice(statusMessage(refreshed.state, refreshed.redactedErrorCode));
    } finally {
      setBusy(false);
    }
  }

  async function transferSelectedFields() {
    if (!run || selectedFields.length === 0 || run.state !== "Succeeded") return;
    setBusy(true);
    setError("");
    setNotice("");
    try {
      const route = run.taskType === "ClericalWording"
        ? "accept-note-fields"
        : "review-literal-fields";
      const payload = await callApi(`/drafts/${run.draft.id}/${route}`, "POST", {
        expectedEncounterVersion: run.encounterVersion,
        selectedFields
      });
      if (payload === null) return;
      setRun(null);
      setSelectedFields([]);
      setNotice("Selected fields were transferred to the saved editable draft. Manual input buffers were not overwritten; review the refreshed saved source before another run.");
      await onApplied();
    } finally {
      setBusy(false);
    }
  }

  async function rejectRun() {
    if (!run) return;
    setBusy(true);
    setError("");
    try {
      const payload = await callApi(`/drafts/${run.draft.id}/reject`, "POST", {
        expectedEncounterVersion: run.encounterVersion,
        reasonCode: "clinician_rejected"
      });
      const result = asObject(payload);
      if (result) {
        setRun(null);
        setNotice("Assistance proposal rejected. No authoritative fields were changed.");
      }
    } finally {
      setBusy(false);
    }
  }

  function toggleField(field: string) {
    setSelectedFields(current => current.includes(field)
      ? current.filter(selected => selected !== field)
      : [...current, field]);
  }

  const canRun = Boolean(encounter && revision && confirmed && profile?.isEnabled && !busy);
  const stateBadgeClass = profile?.isEnabled ? "badge-success" : "badge-neutral";

  return (
    <section className="assistance-panel" aria-labelledby="assistance-heading">
      <div className="section-head">
        <div>
          <h3 id="assistance-heading">Bounded assistance review - Dentist only</h3>
          <p className="muted">Synthetic/demo wording support. Draft suggestions only — review every field before applying. Not for clinical diagnosis or autonomous prescribing.</p>
        </div>
        <span className={`badge ${stateBadgeClass}`}>{profile?.isEnabled ? "Enabled" : "Disabled"}</span>
      </div>

      <div className="assistance-governance">
        {profileError && <p role="alert" className="alert alert-info">{profileError}</p>}
        {profile && (
          <>
            <div className="badges-row">
              <span className="badge badge-accent">Provider: {profile.provider}</span>
              <span className="badge badge-neutral">Policy: {profile.policyVersion}</span>
              <span className="badge badge-neutral">Configuration: {profile.configurationState}</span>
              <span className={`badge ${profile.medicationLiteralTransferEnabled ? "badge-danger" : "badge-neutral"}`}>
                Medication literal transfer: {profile.medicationLiteralTransferEnabled ? "Unexpectedly enabled; transfer unavailable here" : "Disabled"}
              </span>
            </div>
            <p className="muted assistance-limits">
              Model: {profile.model || "Not configured"} | Timeout: {profile.timeoutSeconds}s | Input/output limits: {profile.maxInputChars}/{profile.maxOutputChars} characters | Runs per encounter: {profile.maxRunsPerEncounter}
            </p>
            {profile.medicationLiteralTransferEnabled && (
              <p role="alert" className="alert alert-danger">Medication transfer is blocked in this panel. Do not use assistance for medication fields.</p>
            )}
          </>
        )}
      </div>

      <p className="alert alert-info assistance-notice">
        Unsaved manual text stays in this browser and is not sent. Assistance uses only the saved revision shown below. Manual P04 drafting and approval continue when assistance is unavailable.
      </p>

      <div className="grid-two">
        <div>
          <strong>Task</strong>
          <p className="muted">Clerical Wording proposes note-only text. Literal Capture returns validated verbatim source spans.</p>
        </div>
        <label className="field">
          <span>Source language</span>
          <select value={sourceLocale} onChange={event => setSourceLocale(event.target.value as AssistanceRun["sourceLocale"])}>
            <option value="en">English (en)</option>
            <option value="ml">Malayalam (ml)</option>
            <option value="en-ml">English + Malayalam (en-ml)</option>
          </select>
        </label>
      </div>

      <div className="assistance-source">
        <strong>Saved source revision {revision?.revisionNumber ?? "unavailable"}</strong>
        <div className="grid-two">
          <div><span className="assistance-field-label">Findings</span><pre lang={sourceLocale}>{revision?.findings || "(empty)"}</pre></div>
          <div><span className="assistance-field-label">Patient instructions</span><pre lang={sourceLocale}>{revision?.patientInstructions || "(empty)"}</pre></div>
        </div>
      </div>

      <label className="assistance-confirm">
        <input
          type="checkbox"
          checked={confirmed}
          disabled={!revision || !encounter}
          onChange={event => setConfirmed(event.target.checked)}
        />
        <span>I confirm this saved revision as the source for a non-authoritative draft proposal.</span>
      </label>

      <div className="actions-row">
        <button type="button" className="btn btn-primary" onClick={() => void createRun("ClericalWording")} disabled={!canRun}>
          {busy ? "Working..." : "Run Clerical Wording"}
        </button>
        <button type="button" className="btn btn-primary" onClick={() => void createRun("LiteralCapture")} disabled={!canRun}>
          {busy ? "Working..." : "Run Literal Capture"}
        </button>
      </div>

      {!profile?.isEnabled && !profileError && (
        <p className="muted">Assistance is disabled or not configured. Manual P04 drafting and approval continue unimpeded.</p>
      )}
      {error && <p role="alert" className="alert alert-danger">{error}</p>}
      {notice && <p role="status" className="alert alert-info">{notice}</p>}

      {staleConflict && (
        <div className="alert alert-info assistance-stale">
          <span>The saved source changed. No proposal fields were transferred. Reload is optional and requires confirmation if local manual edits exist.</span>
          <button type="button" className="btn" onClick={() => void onReload()} disabled={busy}>Review and reload saved source</button>
        </div>
      )}

      {run && (
        <div className="assistance-run">
          <div className="section-head">
            <div>
              <h4>Run review: {run.state}</h4>
              <p className="muted">Source revision {run.sourceRevisionNumber} | {run.taskType} | {run.sourceLocale}{run.latencyMs === null ? "" : ` | ${run.latencyMs} ms`}</p>
            </div>
            <button type="button" className="btn btn-small" onClick={() => void refreshRun()} disabled={busy}>Refresh run</button>
          </div>
          <p className={`alert ${run.state === "Succeeded" ? "alert-info" : "alert-danger"}`}>
            {statusMessage(run.state, run.redactedErrorCode)}
            {run.redactedErrorCode && <span> Redacted code: <code>{run.redactedErrorCode}</code></span>}
          </p>
          {run.outOfScopeAttemptCount > 0 && <p className="muted">Out-of-scope attempt count: {run.outOfScopeAttemptCount}</p>}
          {run.abstentionCount > 0 && <p className="muted">Abstentions: {run.abstentionCount}</p>}

          {run.draft.ambiguities.length > 0 && (
            <div className="assistance-warnings" role="status">
              <strong>Validation warnings / abstentions</strong>
              <ul>{run.draft.ambiguities.map((item, index) => <li key={`${item.fieldKey ?? "run"}-${item.reasonCode}-${index}`}>{item.fieldKey ? `${item.fieldKey}: ` : ""}{item.reasonCode}</li>)}</ul>
            </div>
          )}

          {Object.entries(run.draft.allowedFields).filter(([field]) => NOTE_FIELDS.has(field)).map(([field, proposed]) => (
            <article className="assistance-field-review" key={field}>
              <h4>{field}</h4>
              <div className="grid-two">
                <div>
                  <span className="assistance-field-label">Current saved value</span>
                  <pre lang={run.sourceLocale}>{currentValues[field] || "(empty)"}</pre>
                </div>
                <div>
                  <span className="assistance-field-label">Proposed draft text</span>
                  <pre lang={run.sourceLocale}>{proposed}</pre>
                </div>
              </div>
              <label className="assistance-confirm">
                <input
                  type="checkbox"
                  checked={selectedFields.includes(field)}
                  disabled={run.state !== "Succeeded" || run.draft.reviewStatus !== "PendingReview" || busy}
                  onChange={() => toggleField(field)}
                />
                <span>Explicitly select {field} for transfer</span>
              </label>
            </article>
          ))}

          {run.draft.sourceRefs.length > 0 && (
            <div className="assistance-provenance">
              <strong>Validated source provenance</strong>
              <ul>
                {run.draft.sourceRefs.map((reference, index) => (
                  <li key={`${reference.fieldKey}-${reference.startCodePoint}-${index}`}>
                    {reference.fieldKey}, code points [{reference.startCodePoint}, {reference.endCodePoint}): <mark lang={run.sourceLocale}>{reference.copiedVerbatimText}</mark>
                  </li>
                ))}
              </ul>
            </div>
          )}

          {Object.keys(run.draft.allowedFields).every(field => !NOTE_FIELDS.has(field)) && (
            <p className="muted">No transferable note fields were proposed. Medication literal transfer remains disabled.</p>
          )}
          <div className="actions-row">
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => void transferSelectedFields()}
              disabled={busy || run.state !== "Succeeded" || run.draft.reviewStatus !== "PendingReview" || selectedFields.length === 0}
            >
              Apply Selected Fields
            </button>
            <button type="button" className="btn btn-danger" onClick={() => void rejectRun()} disabled={busy || run.draft.reviewStatus === "Rejected" || run.draft.reviewStatus === "Invalidated"}>
              Reject Run
            </button>
          </div>
        </div>
      )}
    </section>
  );
}
