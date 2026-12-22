"use client";

import { useCallback, useEffect, useRef, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type {
  CareGrantItem,
  PatientChart,
  PatientChartHistory,
  PatientDemographics
} from "../../lib/types";

type DentistChartPanelProps = {
  clinicId: number;
  clinicName: string;
  onAccessDenied: (status: number, message: string) => void;
};

export function DentistChartPanel({
  clinicId,
  clinicName,
  onAccessDenied
}: DentistChartPanelProps) {
  const [patients, setPatients] = useState<PatientDemographics[]>([]);
  const [careGrants, setCareGrants] = useState<CareGrantItem[]>([]);
  const [selectedRegistrationId, setSelectedRegistrationId] = useState<string>("");
  const [chart, setChart] = useState<PatientChart | null>(null);
  const [history, setHistory] = useState<PatientChartHistory | null>(null);
  const [loadingList, setLoadingList] = useState(false);
  const [loadingChart, setLoadingChart] = useState(false);
  const [mutating, setMutating] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);
  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const chartLoadControllerRef = useRef<AbortController | null>(null);
  const chartLoadRequestIdRef = useRef(0);

  const [amendTargetId, setAmendTargetId] = useState<string | null>(null);
  const [amendStatement, setAmendStatement] = useState("");
  const [amendNote, setAmendNote] = useState("");

  const [allergyAssertionType, setAllergyAssertionType] = useState<"NoKnownAllergies" | "Allergy" | "Unknown">("NoKnownAllergies");
  const [allergenInput, setAllergenInput] = useState("");
  const [reactionInput, setReactionInput] = useState("");
  const [severityInput, setSeverityInput] = useState("");
  const [allergyNoteInput, setAllergyNoteInput] = useState("");

  const loadScopedPatients = useCallback(async () => {
    setLoadingList(true);
    setErrorMessage(null);
    try {
      const [patientsResp, grantsResp] = await Promise.all([
        fetch(`/api/web/proxy/clinic-patients?clinicId=${clinicId}`, { cache: "no-store" }),
        fetch(`/api/web/proxy/clinics/${clinicId}/care-grants`, { cache: "no-store" })
      ]);

      if (patientsResp.status === 401 || patientsResp.status === 403) {
        onAccessDenied(patientsResp.status, "Dentist care-scoped patient list denied.");
        return;
      }

      if (patientsResp.ok) {
        const list: PatientDemographics[] = await patientsResp.json();
        setPatients(list);
        if (list.length > 0 && !list.some((p) => p.id === selectedRegistrationId)) {
          setSelectedRegistrationId(list[0]!.id);
        } else if (list.length === 0) {
          setSelectedRegistrationId("");
          setChart(null);
          setHistory(null);
        }
      }

      if (grantsResp.ok) {
        const grants: CareGrantItem[] = await grantsResp.json();
        setCareGrants(grants);
      }
    } catch {
      setErrorMessage("Service unavailable while loading care-scoped patients.");
    } finally {
      setLoadingList(false);
    }
  }, [clinicId, onAccessDenied, selectedRegistrationId]);

  const loadChartAndHistory = useCallback(async (registrationId: string) => {
    chartLoadRequestIdRef.current += 1;
    const requestId = chartLoadRequestIdRef.current;
    chartLoadControllerRef.current?.abort();
    const controller = new AbortController();
    chartLoadControllerRef.current = controller;
    if (!registrationId) {
      setChart(null);
      setHistory(null);
      setLoadingChart(false);
      return;
    }
    setChart(null);
    setHistory(null);
    setLoadingChart(true);
    setErrorMessage(null);

    try {
      const [chartResp, historyResp] = await Promise.all([
        fetch(`/api/web/proxy/clinic-patients/${registrationId}/chart?purpose=direct_care`, {
          cache: "no-store",
          headers: { "X-Access-Purpose": "direct_care" },
          signal: controller.signal
        }),
        fetch(`/api/web/proxy/chart/${registrationId}/history?purpose=direct_care`, {
          cache: "no-store",
          headers: { "X-Access-Purpose": "direct_care" },
          signal: controller.signal
        })
      ]);
      if (controller.signal.aborted || chartLoadRequestIdRef.current !== requestId) return;

      if (chartResp.status === 401 || chartResp.status === 403 || chartResp.status === 404) {
        const err = (await chartResp.json().catch(() => null)) as { error?: string } | null;
        onAccessDenied(chartResp.status, `Chart access denied (${err?.error ?? "revoked or missing care grant"}).`);
        setChart(null);
        setHistory(null);
        return;
      }

      if (!chartResp.ok || !historyResp.ok) {
        setChart(null);
        setHistory(null);
        setErrorMessage("Unable to load patient chart.");
        return;
      }

      const chartData: PatientChart = await chartResp.json();
      const historyData: PatientChartHistory = await historyResp.json();
      if (controller.signal.aborted || chartLoadRequestIdRef.current !== requestId) return;
      if (chartData.patientRegistrationId !== registrationId) {
        setChart(null);
        setHistory(null);
        setErrorMessage("Loaded chart patient does not match the selected patient.");
        return;
      }
      setChart(chartData);
      setHistory(historyData);
    } catch (error) {
      if ((error instanceof DOMException && error.name === "AbortError") ||
          controller.signal.aborted ||
          chartLoadRequestIdRef.current !== requestId) return;
      setChart(null);
      setHistory(null);
      setErrorMessage("Service unavailable while loading patient chart.");
    } finally {
      if (!controller.signal.aborted && chartLoadRequestIdRef.current === requestId) {
        setLoadingChart(false);
      }
    }
  }, [onAccessDenied]);

  useEffect(() => {
    void loadScopedPatients();
  }, [loadScopedPatients]);

  useEffect(() => {
    chartLoadRequestIdRef.current += 1;
    chartLoadControllerRef.current?.abort();
    setChart(null);
    setHistory(null);
    setLoadingChart(false);
    if (selectedRegistrationId) {
      void loadChartAndHistory(selectedRegistrationId);
    }
    return () => {
      chartLoadRequestIdRef.current += 1;
      chartLoadControllerRef.current?.abort();
    };
  }, [selectedRegistrationId, loadChartAndHistory]);

  async function sendChartMutation(payload: Record<string, unknown>, successText: string) {
    if (!chart) return;
    setMutating(true);
    setConflictBanner(null);
    setStatusMessage(null);
    setErrorMessage(null);

    try {
      const response = await fetch(`/api/web/proxy/chart/${chart.patientRegistrationId}/verify?purpose=direct_care`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "X-Access-Purpose": "direct_care"
        },
        body: JSON.stringify({
          expectedVersion: chart.version,
          purpose: "direct_care",
          ...payload
        })
      });

      if (response.status === 401 || response.status === 403 || response.status === 404) {
        const err = (await response.json().catch(() => null)) as { error?: string } | null;
        onAccessDenied(response.status, `Chart mutation denied (${err?.error ?? "care grant revoked"}).`);
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Version conflict (HTTP 409): The chart was updated by another request or stale version was sent. Reloaded latest chart state."
        );
        await loadChartAndHistory(chart.patientRegistrationId);
        return;
      }

      if (!response.ok) {
        const err = (await response.json().catch(() => null)) as { error?: string } | null;
        setErrorMessage(`Unable to update chart (${err?.error ?? `HTTP ${response.status}`}).`);
        return;
      }

      setStatusMessage(successText);
      setAmendTargetId(null);
      setAmendStatement("");
      setAmendNote("");
      await loadChartAndHistory(chart.patientRegistrationId);
    } catch {
      setErrorMessage("Service unavailable while updating chart.");
    } finally {
      setMutating(false);
    }
  }

  async function handleAmendSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!amendTargetId) return;
    await sendChartMutation(
      {
        action: "Amend",
        targetEntryId: amendTargetId,
        amendedStatement: amendStatement.trim(),
        verificationNote: amendNote.trim() || "Clinician amended entry"
      },
      "Created linked revision preserving original statement and verification state."
    );
  }

  async function handleRecordAllergyStatus(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    await sendChartMutation(
      {
        action: "RecordAllergyStatus",
        allergyAssertionType,
        allergen: allergyAssertionType === "Allergy" ? allergenInput.trim() : undefined,
        reactionSummary: allergyAssertionType === "Allergy" ? reactionInput.trim() : undefined,
        reportedSeverityLabel: allergyAssertionType === "Allergy" ? severityInput.trim() : undefined,
        verificationNote: allergyNoteInput.trim() || "Clinician allergy assessment"
      },
      `Recorded explicit allergy status (${allergyAssertionType}).`
    );
    setAllergenInput("");
    setReactionInput("");
    setSeverityInput("");
    setAllergyNoteInput("");
  }

  return (
    <section aria-labelledby="dentist-chart-heading" className="stack">
      <div className="section-head">
        <div>
          <h2 id="dentist-chart-heading">Dentist pre-encounter chart workspace - {clinicName}</h2>
          <p className="muted">
            Access strictly gated by active <code>ClinicPatientCareGrant</code> and <code>purpose=direct_care</code>.
          </p>
        </div>
        <button type="button" className="btn btn-small" onClick={() => void loadScopedPatients()} disabled={loadingList}>
          {loadingList ? "Refreshing..." : "Refresh care grants"}
        </button>
      </div>

      {conflictBanner && <div className="alert alert-danger" role="alert">{conflictBanner}</div>}
      {statusMessage && <p className="alert alert-success" role="status">{statusMessage}</p>}
      {errorMessage && <p className="alert alert-danger" role="alert">{errorMessage}</p>}

      {patients.length === 0 ? (
        <p className="muted">
          No active care grants assigned to you in {clinicName}. Ask a ClinicAdmin to issue a ClinicPatientCareGrant.
        </p>
      ) : (
        <div className="grid-two">
          <label className="field">
            <span>Care-scoped patients ({patients.length})</span>
            <select
              value={selectedRegistrationId}
              onChange={(e) => setSelectedRegistrationId(e.target.value)}
            >
              {patients.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.chartRef} | {p.fullName}
                </option>
              ))}
            </select>
          </label>
          <div className="field">
            <span>Active care grants</span>
            <div className="muted">
              {careGrants.length} active grant(s) for direct care in clinic #{clinicId}
            </div>
          </div>
        </div>
      )}

      {loadingChart && <p className="muted">Loading chart...</p>}

      {chart && (
        <div className="stack">
          <div className={allergyBannerClass(chart.allergyContext.status)} role="region" aria-label="Allergy context">
            <div className="section-head">
              <div>
                <strong>Allergy Context ({chart.chartRef} - {chart.fullName})</strong>
                <div className="badge-row">
                  <span className={allergyStatusBadgeClass(chart.allergyContext.status)}>
                    {allergyStatusDisplay(chart.allergyContext.status)}
                  </span>
                  <span className="badge badge-neutral">Source: {chart.allergyContext.source}</span>
                  <span className="badge badge-neutral">
                    Verification: {chart.allergyContext.verificationState}
                  </span>
                  <span className="badge badge-accent">Chart v{chart.version}</span>
                </div>
              </div>
            </div>

            {chart.allergyContext.records.length > 0 && (
              <ul className="dentist-list">
                {chart.allergyContext.records.map((rec) => (
                  <li key={rec.id}>
                    <strong>
                      {rec.assertionType === "NoKnownAllergies"
                        ? "Explicit No Known Allergies"
                        : `Allergy: ${rec.allergen ?? "Unspecified"}`}
                    </strong>
                    {rec.reactionSummary ? ` | Reaction: ${rec.reactionSummary}` : ""}
                    {rec.reportedSeverityLabel ? ` | Label: ${rec.reportedSeverityLabel}` : ""} —{" "}
                    <span className="muted">
                      {rec.source} / {rec.verificationState}
                    </span>
                  </li>
                ))}
              </ul>
            )}
          </div>

          <form onSubmit={handleRecordAllergyStatus} className="form-stack subpanel">
            <h3>Record explicit allergy status</h3>
            <div className="grid-two">
              <label className="field">
                <span>Allergy status</span>
                <select
                  value={allergyAssertionType}
                  onChange={(e) => setAllergyAssertionType(e.target.value as typeof allergyAssertionType)}
                >
                  <option value="NoKnownAllergies">No Known Allergies (Explicit)</option>
                  <option value="Allergy">Allergies Present</option>
                  <option value="Unknown">Unknown — Not Assessed</option>
                </select>
              </label>
              <label className="field">
                <span>Verification note</span>
                <input
                  type="text"
                  placeholder="Reviewed with patient"
                  value={allergyNoteInput}
                  onChange={(e) => setAllergyNoteInput(e.target.value)}
                />
              </label>
            </div>
            {allergyAssertionType === "Allergy" && (
              <div className="grid-three">
                <label className="field">
                  <span>Allergen</span>
                  <input
                    type="text"
                    required
                    value={allergenInput}
                    onChange={(e) => setAllergenInput(e.target.value)}
                  />
                </label>
                <label className="field">
                  <span>Reaction summary</span>
                  <input
                    type="text"
                    value={reactionInput}
                    onChange={(e) => setReactionInput(e.target.value)}
                  />
                </label>
                <label className="field">
                  <span>Reported severity label</span>
                  <input
                    type="text"
                    value={severityInput}
                    onChange={(e) => setSeverityInput(e.target.value)}
                  />
                </label>
              </div>
            )}
            <div className="actions-row">
              <button type="submit" className="btn btn-primary" disabled={mutating}>
                Save allergy assessment
              </button>
            </div>
          </form>

          <div>
            <h3>Active chart history entries ({chart.historyEntries.length})</h3>
            {chart.historyEntries.length === 0 ? (
              <p className="muted">No history entries recorded yet.</p>
            ) : (
              <div className="stack-tight">
                {chart.historyEntries.map((entry) => (
                  <article key={entry.id} className="subpanel">
                    <div className="section-head">
                      <div className="badge-row">
                        <span className="badge badge-neutral">{entry.type}</span>
                        <span className="badge badge-neutral">{entry.source}</span>
                        <span className={verificationBadgeClass(entry.verificationState)}>
                          {entry.verificationState}
                        </span>
                        {entry.supersedesEntryId && (
                          <span className="badge badge-accent">Amendment revision</span>
                        )}
                      </div>
                      <div className="actions-row">
                        <button
                          type="button"
                          className="btn btn-small"
                          disabled={mutating}
                          onClick={() =>
                            void sendChartMutation(
                              {
                                action: "Verify",
                                targetEntryId: entry.id,
                                verificationNote: "Verified during clinical review"
                              },
                              "Entry verified."
                            )
                          }
                        >
                          Verify
                        </button>
                        <button
                          type="button"
                          className="btn btn-small btn-danger"
                          disabled={mutating}
                          onClick={() =>
                            void sendChartMutation(
                              {
                                action: "Dispute",
                                targetEntryId: entry.id,
                                verificationNote: "Disputed during clinical review"
                              },
                              "Entry marked Disputed."
                            )
                          }
                        >
                          Dispute
                        </button>
                        <button
                          type="button"
                          className="btn btn-small"
                          disabled={mutating}
                          onClick={() => {
                            setAmendTargetId(entry.id);
                            setAmendStatement(entry.statement);
                            setAmendNote("");
                          }}
                        >
                          Amend
                        </button>
                      </div>
                    </div>
                    <p>{entry.statement}</p>
                    <p className="muted">
                      Entered by <code>{entry.enteredByRole}</code> at{" "}
                      <code>{new Date(entry.recordedAtUtc).toISOString()}</code>
                      {entry.verificationNote ? ` | Note: ${entry.verificationNote}` : ""}
                    </p>
                  </article>
                ))}
              </div>
            )}
          </div>

          {amendTargetId && (
            <form onSubmit={handleAmendSubmit} className="form-stack subpanel">
              <h3>Amend entry (append-only revision)</h3>
              <label className="field">
                <span>Amended statement</span>
                <textarea
                  rows={2}
                  required
                  value={amendStatement}
                  onChange={(e) => setAmendStatement(e.target.value)}
                />
              </label>
              <label className="field">
                <span>Amendment note</span>
                <input
                  type="text"
                  value={amendNote}
                  onChange={(e) => setAmendNote(e.target.value)}
                />
              </label>
              <div className="actions-row">
                <button type="submit" className="btn btn-primary" disabled={mutating}>
                  Save linked amendment
                </button>
                <button type="button" className="btn btn-small" onClick={() => setAmendTargetId(null)}>
                  Cancel
                </button>
              </div>
            </form>
          )}

          {history && (
            <details className="subpanel">
              <summary className="harness-summary">
                Full Revision &amp; Verification History ({history.historyEntries.length} entries, {history.verificationEvents.length} events)
              </summary>
              <div className="table-scroll harness-body">
                <table>
                  <thead>
                    <tr>
                      <th>Time (UTC)</th>
                      <th>Action</th>
                      <th>Source / State</th>
                      <th>Version</th>
                      <th>Details</th>
                    </tr>
                  </thead>
                  <tbody>
                    {history.verificationEvents.map((evt) => (
                      <tr key={evt.id}>
                        <td><code>{new Date(evt.occurredAtUtc).toISOString()}</code></td>
                        <td><code>{evt.action}</code></td>
                        <td>{evt.source} / {evt.verificationState}</td>
                        <td>v{evt.registrationVersion}</td>
                        <td>
                          {evt.verificationNote ?? "-"}
                          {evt.supersedesEntryId ? ` (supersedes ${evt.supersedesEntryId})` : ""}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            </details>
          )}

          <p className="muted">{chart.disclaimers.join(" ")}</p>
        </div>
      )}
    </section>
  );
}

function allergyStatusDisplay(status: PatientChart["allergyContext"]["status"]): string {
  switch (status) {
    case "Unknown":
      return "Unknown - Not Assessed";
    case "NoKnownAllergies":
      return "No Known Allergies (Explicit)";
    case "Present":
      return "Allergies Present";
  }
}

function allergyBannerClass(status: PatientChart["allergyContext"]["status"]): string {
  switch (status) {
    case "Present":
      return "alert alert-danger";
    case "NoKnownAllergies":
      return "alert alert-success";
    default:
      return "subpanel";
  }
}

function allergyStatusBadgeClass(status: PatientChart["allergyContext"]["status"]): string {
  switch (status) {
    case "Present":
      return "badge badge-danger";
    case "NoKnownAllergies":
      return "badge badge-success";
    default:
      return "badge badge-neutral";
  }
}

function verificationBadgeClass(state: string): string {
  switch (state) {
    case "Verified":
      return "badge badge-success";
    case "Disputed":
      return "badge badge-danger";
    default:
      return "badge badge-neutral";
  }
}
