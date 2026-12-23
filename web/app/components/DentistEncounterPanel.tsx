"use client";

import { useEffect, useMemo, useRef, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import { DentistAssistancePanel } from "./DentistAssistancePanel";
import { DentistProtectedDocuments, type DentistApprovalReference } from "./DentistProtectedDocuments";

type Props = { clinicId: number; clinicName: string; onAccessDenied: (status: number, message: string) => void };

type PatientRow = { id: string; chartRef: string; fullName: string };
type EncounterRow = any;

const SAFE_ERROR_CODES = new Set([
  "csrf_validation_failed",
  "forbidden",
  "geolocation_query_disallowed",
  "invalid_purpose",
  "invalid_route",
  "not_found",
  "service_unavailable",
  "unauthorized"
]);

async function safeErrorCode(response: Response): Promise<string> {
  const body: unknown = await response.json().catch(() => null);
  if (typeof body !== "object" || body === null || !("error" in body)) return "error_code_unavailable";
  const code = (body as { error?: unknown }).error;
  return typeof code === "string" && SAFE_ERROR_CODES.has(code)
    ? code
    : "error_code_unavailable";
}

export function DentistEncounterPanel({ clinicId, clinicName, onAccessDenied }: Props) {
  const [patients, setPatients] = useState<PatientRow[]>([]);
  const [selectedId, setSelectedId] = useState("");
  const [encounters, setEncounters] = useState<EncounterRow[]>([]);
  const [chart, setChart] = useState<any>(null);
  const [loadedPatientId, setLoadedPatientId] = useState("");
  const [loading, setLoading] = useState(false);
  const [status, setStatus] = useState("");
  const [error, setError] = useState("");
  const [findings, setFindings] = useState("");
  const [instructions, setInstructions] = useState("");
  const [medicationCode, setMedicationCode] = useState("");
  const [medicationName, setMedicationName] = useState("");
  const [dose, setDose] = useState("");
  const [frequency, setFrequency] = useState("");
  const [duration, setDuration] = useState("");
  const [route, setRoute] = useState("");
  const [correctionReason, setCorrectionReason] = useState("");
  const requestRef = useRef(0);
  const abortRef = useRef<AbortController | null>(null);

  useEffect(() => {
    void (async () => {
      const response = await fetch(`/api/web/proxy/clinic-patients?clinicId=${clinicId}`, { cache: "no-store" });
      if (response.status === 401 || response.status === 403) { onAccessDenied(response.status, "Encounter patient scope denied."); return; }
      if (response.ok) {
        const rows: PatientRow[] = await response.json();
        setPatients(rows);
        if (rows.length && !rows.some(x => x.id === selectedId)) setSelectedId(rows[0]!.id);
        if (!rows.length) setSelectedId("");
      }
    })();
  }, [clinicId, onAccessDenied, selectedId]);

  useEffect(() => {
    abortRef.current?.abort();
    const controller = new AbortController();
    abortRef.current = controller;
    const requestId = ++requestRef.current;
    setEncounters([]); setChart(null); setStatus(""); setError("");
    setLoadedPatientId("");
    if (!selectedId) { setLoading(false); return; }
    setLoading(true);
    void (async () => {
      try {
        const [encResp, chartResp] = await Promise.all([
          fetch(`/api/web/proxy/encounters?clinicId=${clinicId}&patientRegistrationId=${selectedId}`, { cache: "no-store", signal: controller.signal }),
          fetch(`/api/web/proxy/clinic-patients/${selectedId}/chart?purpose=direct_care`, { cache: "no-store", headers: { "X-Access-Purpose": "direct_care" }, signal: controller.signal })
        ]);
        if (controller.signal.aborted || requestRef.current !== requestId) return;
        const failedResponse = [encResp, chartResp].find(response => !response.ok);
        if (failedResponse) {
          const errorCode = await safeErrorCode(failedResponse);
          const message = `Unable to load encounter workspace (HTTP ${failedResponse.status}; ${errorCode}).`;
          if ([401, 403, 404].includes(failedResponse.status)) onAccessDenied(failedResponse.status, message);
          else setError(message);
          setEncounters([]); setChart(null);
          return;
        }
        const nextEncounters: EncounterRow[] = await encResp.json();
        setEncounters(nextEncounters);
        setChart(await chartResp.json());
        setLoadedPatientId(selectedId);
      } catch (caught) {
        if (controller.signal.aborted) return;
        setEncounters([]); setChart(null); setError("Unable to load encounter workspace (HTTP status unavailable; network_error).");
      } finally {
        if (!controller.signal.aborted && requestRef.current === requestId) setLoading(false);
      }
    })();
    return () => { controller.abort(); requestRef.current++; };
  }, [selectedId, clinicId, onAccessDenied]);

  async function mutate(path: string, method: "POST" | "PUT", body: unknown) {
    setError(""); setStatus("");
    const response = await fetch(`/api/web/proxy${path}`, {
      method,
      cache: "no-store",
      headers: { "Content-Type": "application/json", "X-Requested-With": CSRF_HEADER_VALUE, "Idempotency-Key": crypto.randomUUID() },
      body: JSON.stringify(body)
    });
    if (!response.ok) {
      const errorCode = await safeErrorCode(response);
      const message = `Encounter mutation failed (HTTP ${response.status}; ${errorCode}).`;
      if (response.status === 401 || response.status === 403) onAccessDenied(response.status, message);
      else setError(message);
      return;
    }
    setStatus("Encounter mutation saved.");
    setEncounters((await loadRows()) as EncounterRow[]);
  }

  async function loadRows() {
    if (!selectedId) return [];
    const response = await fetch(`/api/web/proxy/encounters?clinicId=${clinicId}&patientRegistrationId=${selectedId}`, { cache: "no-store" });
    return response.ok ? response.json() : [];
  }

  async function refreshAfterAssistance() {
    if (!selectedId) return;
    try {
      const response = await fetch(`/api/web/proxy/encounters?clinicId=${clinicId}&patientRegistrationId=${selectedId}`, { cache: "no-store" });
      if (!response.ok) {
        setError("The saved assistance transfer completed, but the encounter refresh failed. Review the saved source before continuing.");
        return;
      }
      setEncounters(await response.json());
    } catch {
      setError("The saved assistance transfer completed, but the encounter refresh failed (network_error). Review the saved source before continuing.");
    }
  }

  async function reloadAfterAssistanceConflict() {
    if (!selectedId) return;
    const hasUnsavedInputs = findings !== (latestRevision?.findings ?? "")
      || instructions !== (latestRevision?.patientInstructions ?? "")
      || medicationCode !== (prescription?.lines?.[0]?.syntheticMedicationCode ?? "")
      || medicationName !== (prescription?.lines?.[0]?.syntheticMedicationName ?? "")
      || dose !== (prescription?.lines?.[0]?.dose ?? "")
      || frequency !== (prescription?.lines?.[0]?.frequency ?? "")
      || duration !== (prescription?.lines?.[0]?.duration ?? "")
      || route !== (prescription?.lines?.[0]?.route ?? "");
    if (hasUnsavedInputs && !window.confirm("Reloading replaces unsaved encounter and prescription input values. Cancel to preserve them; continue only after reviewing this impact.")) {
      return;
    }

    let response: Response;
    try {
      response = await fetch(`/api/web/proxy/encounters?clinicId=${clinicId}&patientRegistrationId=${selectedId}`, { cache: "no-store" });
    } catch {
      setError("Unable to reload the saved encounter (network_error). Local input values were preserved.");
      return;
    }
    if (!response.ok) {
      setError("Unable to reload the saved encounter (service_unavailable). Local input values were preserved.");
      return;
    }
    let rows: EncounterRow[];
    try {
      rows = await response.json();
    } catch {
      setError("Unable to reload the saved encounter (invalid_response). Local input values were preserved.");
      return;
    }
    setEncounters(rows);
    const refreshedLatest = [...rows].sort((a, b) =>
      Date.parse(b.createdAtUtc) - Date.parse(a.createdAtUtc) || b.id.localeCompare(a.id)
    )[0];
    const refreshedRevision = [...(refreshedLatest?.revisions ?? [])].sort((a, b) =>
      b.revisionNumber - a.revisionNumber || b.id.localeCompare(a.id)
    )[0];
    const refreshedPrescription = [...(refreshedLatest?.prescriptions ?? [])].sort((a, b) =>
      Date.parse(b.updatedAtUtc) - Date.parse(a.updatedAtUtc) || b.version - a.version || b.id.localeCompare(a.id)
    )[0];
    setFindings(refreshedRevision?.findings ?? "");
    setInstructions(refreshedRevision?.patientInstructions ?? "");
    setMedicationCode(refreshedPrescription?.lines?.[0]?.syntheticMedicationCode ?? "");
    setMedicationName(refreshedPrescription?.lines?.[0]?.syntheticMedicationName ?? "");
    setDose(refreshedPrescription?.lines?.[0]?.dose ?? "");
    setFrequency(refreshedPrescription?.lines?.[0]?.frequency ?? "");
    setDuration(refreshedPrescription?.lines?.[0]?.duration ?? "");
    setRoute(refreshedPrescription?.lines?.[0]?.route ?? "");
    setError("");
  }

  async function saveDraftContent(event: FormEvent) {
    event.preventDefault();
    if (!selectedId) return;
    await mutate("/encounters", "POST", { clinicId, patientRegistrationId: selectedId, findings, patientInstructions: instructions });
  }

  const latest = [...encounters].sort((a, b) =>
    Date.parse(b.createdAtUtc) - Date.parse(a.createdAtUtc) || b.id.localeCompare(a.id)
  )[0];
  const latestRevision = [...(latest?.revisions ?? [])].sort((a, b) =>
    b.revisionNumber - a.revisionNumber || b.id.localeCompare(a.id)
  )[0];
  const prescription = [...(latest?.prescriptions ?? [])].sort((a, b) =>
    Date.parse(b.updatedAtUtc) - Date.parse(a.updatedAtUtc) || b.version - a.version || b.id.localeCompare(a.id)
  )[0];
  const approvedDocuments = useMemo<DentistApprovalReference[]>(
    () => (latest?.approvalSnapshots ?? []).map((snapshot: any) => ({
      snapshotId: snapshot.id,
      prescriptionId: snapshot.prescriptionDraftId,
      revisionNumber: latest?.revisions?.find((revision: any) => revision.id === snapshot.revisionId)?.revisionNumber ?? 0,
      superseded: (latest?.amendmentLinks ?? []).some((link: any) => link.originalApprovalSnapshotId === snapshot.id)
    })),
    [latest]
  );
  const allergyConflict = chart?.allergyContext?.records?.some((r: any) => r.assertionType === "NoKnownAllergies" && r.verificationState === "Verified")
    && chart?.allergyContext?.records?.some((r: any) => r.assertionType === "Allergy" && r.verificationState === "Unverified");

  async function createPrescription() {
    if (!latest?.id || !latestRevision?.id) return;
    await mutate("/prescriptions", "POST", {
      encounterId: latest.id,
      revisionId: latestRevision.id,
      clinicianNotes: "",
      lines: [{ lineOrder: 1, syntheticMedicationCode: medicationCode, syntheticMedicationName: medicationName, dose, frequency, duration, route, instructions: "" }]
    });
  }

  async function submitReview() {
    if (!prescription?.id) return;
    await mutate(`/prescriptions/${prescription.id}/review`, "POST", { expectedVersion: prescription.version });
  }

  async function rejectPrescription() {
    if (!prescription?.id) return;
    await mutate(`/prescriptions/${prescription.id}/reject`, "POST", { expectedVersion: prescription.version, correctionReason });
  }

  async function approvePrescription() {
    if (!prescription?.id) return;
    await mutate(`/prescriptions/${prescription.id}/approve`, "POST", { expectedVersion: prescription.version, expectedHash: prescription.contentHash });
  }

  async function amendPrescription() {
    if (!prescription?.id) return;
    await mutate(`/prescriptions/${prescription.id}/amend`, "POST", {
      expectedVersion: prescription.version, correctionReason, findings, patientInstructions: instructions,
      lines: [{ lineOrder: 1, syntheticMedicationCode: medicationCode, syntheticMedicationName: medicationName, dose, frequency, duration, route, instructions: "" }]
    });
  }

  return (
    <section aria-labelledby="encounter-heading">
      <div className="stack">
        <h2 id="encounter-heading">Manual Encounter Workspace - {clinicName}</h2>
        {allergyConflict && <div role="alert" className="alert alert-danger"><strong>Allergy conflict:</strong> An unverified Allergy assertion coexists with a verified NoKnownAllergies record. This is NOT medication safety clearance.</div>}
        {loading && <p className="muted">Loading encounter workspace...</p>}
        {error && <p role="alert" className="alert alert-danger">{error}</p>}
        {status && <p role="status" className="alert alert-success">{status}</p>}
        <label className="field">
          <span>Selected synthetic patient</span>
          <select value={selectedId} onChange={e => setSelectedId(e.target.value)} disabled={loading}>
            <option value="">Select patient</option>
            {patients.map(p => <option key={p.id} value={p.id}>{p.chartRef} - {p.fullName}</option>)}
          </select>
        </label>
        {chart && <div className="subpanel"><strong>Chart context:</strong> {chart.fullName} | Allergy status: {chart.allergyContext?.status}</div>}
        <form onSubmit={saveDraftContent} className="form-stack subpanel">
          <h3>Encounter notes (manual authoring)</h3>
          <div className="grid-two">
            <label className="field"><span>Findings</span><textarea rows={4} value={findings} onChange={e => setFindings(e.target.value)} /></label>
            <label className="field"><span>Patient instructions</span><textarea rows={4} value={instructions} onChange={e => setInstructions(e.target.value)} /></label>
          </div>
          <div className="actions-row">
            <button type="submit" className="btn btn-primary" disabled={loading}>Save Draft</button>
          </div>
        </form>
        {selectedId && loadedPatientId === selectedId && (
          <DentistAssistancePanel
            clinicId={clinicId}
            encounter={latest ? { id: latest.id, version: latest.version } : null}
            revision={latestRevision ? {
              id: latestRevision.id,
              revisionNumber: latestRevision.revisionNumber,
              findings: latestRevision.findings,
              patientInstructions: latestRevision.patientInstructions
            } : null}
            prescription={prescription ? { clinicianNotes: prescription.clinicianNotes } : null}
            onAccessDenied={onAccessDenied}
            onApplied={refreshAfterAssistance}
            onReload={reloadAfterAssistanceConflict}
          />
        )}
        <div className="form-stack subpanel">
          <div>
            <h3>Synthetic academic prescription placeholders</h3>
            <p className="muted">Manual-only: no clinical suggestions, autocomplete, or protocol templates.</p>
          </div>
          <div className="grid-three">
            <label className="field"><span>Synthetic medication code</span><input value={medicationCode} onChange={e => setMedicationCode(e.target.value)} /></label>
            <label className="field"><span>Synthetic medication label</span><input value={medicationName} onChange={e => setMedicationName(e.target.value)} /></label>
            <label className="field"><span>Dose</span><input value={dose} onChange={e => setDose(e.target.value)} /></label>
            <label className="field"><span>Frequency</span><input value={frequency} onChange={e => setFrequency(e.target.value)} /></label>
            <label className="field"><span>Duration</span><input value={duration} onChange={e => setDuration(e.target.value)} /></label>
            <label className="field"><span>Route</span><input value={route} onChange={e => setRoute(e.target.value)} /></label>
          </div>
          <div className="actions-row">
            <button type="button" className="btn btn-primary" onClick={createPrescription} disabled={!selectedId || loading}>Save Draft Prescription</button>
          </div>
        </div>
        {prescription && <div className="form-stack subpanel">
          <h3>Prescription workflow</h3>
          {prescription.flags?.filter((f: any) => !f.isResolved).map((f: any) => <p key={f.fieldKey} role="alert" className="alert alert-danger">{f.fieldKey}: {f.messageCode}</p>)}
          <label className="field">
            <span>Rejection/revision reason</span>
            <textarea rows={3} value={correctionReason} onChange={e => setCorrectionReason(e.target.value)} />
          </label>
          <div className="actions-row">
            <button type="button" className="btn" onClick={submitReview}>Submit for Review</button>
            <button type="button" className="btn btn-danger" onClick={rejectPrescription}>Reject</button>
            <button type="button" className="btn btn-primary" onClick={approvePrescription}>Approve Exact Hash/Version</button>
            <button type="button" className="btn" onClick={amendPrescription}>Amend Approved</button>
          </div>
        </div>}
        <div className="form-stack">
          <h3>Version timeline</h3>
          <div className="stack-tight">
            {latest?.revisions?.map((revision: any) => <article key={revision.id} className="subpanel">Revision {revision.revisionNumber} | {revision.status} | {revision.contentHash.slice(0, 12)}</article>)}
            {latest?.approvalSnapshots?.map((snapshot: any) => <article key={snapshot.id} className="subpanel">Immutable Approval | Hash {snapshot.reviewedHash.slice(0, 12)}</article>)}
            {latest?.amendmentLinks?.map((link: any) => <article key={link.id} className="subpanel">Amendment {link.originalRevisionId.slice(0, 8)} → {link.newRevisionId.slice(0, 8)}</article>)}
            {!latest?.revisions?.length && !latest?.approvalSnapshots?.length && !latest?.amendmentLinks?.length && <p className="muted">No encounter versions yet.</p>}
          </div>
        </div>
        {selectedId && loadedPatientId === selectedId && approvedDocuments.length > 0 && (
          <DentistProtectedDocuments
            key={selectedId}
            selectedPatientId={selectedId}
            approvals={approvedDocuments}
            onAccessDenied={onAccessDenied}
          />
        )}
      </div>
    </section>
  );
}
