"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type { PatientDemographics } from "../../lib/types";

type PatientHistoryReportPanelProps = {
  onAccessDenied: (status: number, message: string) => void;
};

type ReportSubmitResponse = {
  patientRegistrationId: string;
  registrationVersion: number;
  historyEntryId: string;
  allergyRecordId: string | null;
  source: string;
  verificationState: string;
  recordedAtUtc: string;
};

export function PatientHistoryReportPanel({ onAccessDenied }: PatientHistoryReportPanelProps) {
  const [registrations, setRegistrations] = useState<PatientDemographics[]>([]);
  const [selectedRegId, setSelectedRegId] = useState("");
  const [reportKind, setReportKind] = useState<"history" | "allergy" | "no_known_allergies">("history");
  const [entryType, setEntryType] = useState<"MedicalHistory" | "MedicationHistory" | "DentalHistory" | "GeneralNote">("MedicalHistory");
  const [statement, setStatement] = useState("");
  const [allergen, setAllergen] = useState("");
  const [reactionSummary, setReactionSummary] = useState("");
  const [severityLabel, setSeverityLabel] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadRegistrations = useCallback(async () => {
    try {
      const response = await fetch("/api/web/proxy/patient/registrations", { cache: "no-store" });
      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Unable to read patient clinic registrations.");
        return;
      }
      if (!response.ok) return;
      const data: PatientDemographics[] = await response.json();
      setRegistrations(data);
      if (data.length > 0 && !selectedRegId) {
        setSelectedRegId(data[0]!.id);
      }
    } catch {
      // Non-fatal on initial load
    }
  }, [onAccessDenied, selectedRegId]);

  useEffect(() => {
    void loadRegistrations();
  }, [loadRegistrations]);

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!selectedRegId) return;

    setSubmitting(true);
    setStatusMessage(null);
    setErrorMessage(null);

    try {
      const response = await fetch("/api/web/proxy/patient/history-reports?purpose=patient_self_report", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify({
          patientRegistrationId: selectedRegId,
          reportKind,
          entryType: reportKind === "history" ? entryType : undefined,
          statement: statement.trim() ? statement.trim() : undefined,
          allergen: reportKind === "allergy" ? allergen.trim() : undefined,
          reactionSummary: reportKind === "allergy" && reactionSummary.trim() ? reactionSummary.trim() : undefined,
          reportedSeverityLabel: reportKind === "allergy" && severityLabel.trim() ? severityLabel.trim() : undefined,
          purpose: "patient_self_report"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Patient history submission denied for current scope.");
        return;
      }

      if (!response.ok) {
        const body = (await response.json().catch(() => null)) as { error?: string } | null;
        setErrorMessage(`Unable to submit report (${body?.error ?? `HTTP ${response.status}`}).`);
        return;
      }

      const result: ReportSubmitResponse = await response.json();
      setStatusMessage(
        `Submitted as ${result.source} (${result.verificationState}) at chart version v${result.registrationVersion}. Unverified patient report - requires dentist review.`
      );
      setStatement("");
      setAllergen("");
      setReactionSummary("");
      setSeverityLabel("");
      await loadRegistrations();
    } catch {
      setErrorMessage("Service unavailable while submitting patient report.");
    } finally {
      setSubmitting(false);
    }
  }

  return (
    <section aria-labelledby="patient-history-report-heading">
      <div className="section-head">
        <div>
          <h2 id="patient-history-report-heading">Report History / Allergy (Unverified)</h2>
          <p className="muted">
            Unverified patient report - requires dentist review. Submissions are append-only and never overwrite clinician-verified chart entries.
          </p>
        </div>
        <span className="badge badge-neutral">Source: PatientReported | Unverified</span>
      </div>

      {statusMessage && <p className="alert alert-success" role="status">{statusMessage}</p>}
      {errorMessage && <p className="alert alert-danger" role="alert">{errorMessage}</p>}

      {registrations.length === 0 ? (
        <p className="muted">
          No linked clinic patient registration found yet. Ask clinic reception to register or link your chart record.
        </p>
      ) : (
        <form onSubmit={handleSubmit} className="form-stack">
          <div className="grid-two">
            <label className="field">
              <span>Clinic registration</span>
              <select
                value={selectedRegId}
                onChange={(e) => setSelectedRegId(e.target.value)}
                required
              >
                {registrations.map((reg) => (
                  <option key={reg.id} value={reg.id}>
                    Clinic #{reg.clinicId} | {reg.chartRef} ({reg.fullName})
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Report kind</span>
              <select
                value={reportKind}
                onChange={(e) => setReportKind(e.target.value as typeof reportKind)}
              >
                <option value="history">Medical / Medication / Dental History</option>
                <option value="allergy">Specific Allergy Report</option>
                <option value="no_known_allergies">Explicit No Known Allergies Report</option>
              </select>
            </label>
          </div>

          {reportKind === "history" && (
            <label className="field">
              <span>History category</span>
              <select
                value={entryType}
                onChange={(e) => setEntryType(e.target.value as typeof entryType)}
              >
                <option value="MedicalHistory">Medical History</option>
                <option value="MedicationHistory">Medication History</option>
                <option value="DentalHistory">Dental History</option>
                <option value="GeneralNote">General Note</option>
              </select>
            </label>
          )}

          {reportKind === "allergy" && (
            <div className="grid-three">
              <label className="field">
                <span>Allergen</span>
                <input
                  type="text"
                  required
                  placeholder="Penicillin"
                  value={allergen}
                  onChange={(e) => setAllergen(e.target.value)}
                />
              </label>
              <label className="field">
                <span>Reaction summary (optional)</span>
                <input
                  type="text"
                  placeholder="Hives"
                  value={reactionSummary}
                  onChange={(e) => setReactionSummary(e.target.value)}
                />
              </label>
              <label className="field">
                <span>Reported severity label (optional)</span>
                <input
                  type="text"
                  placeholder="Moderate"
                  value={severityLabel}
                  onChange={(e) => setSeverityLabel(e.target.value)}
                />
              </label>
            </div>
          )}

          <label className="field">
            <span>{reportKind === "history" ? "Statement" : "Additional note (optional)"}</span>
            <textarea
              rows={2}
              required={reportKind === "history"}
              placeholder={
                reportKind === "no_known_allergies"
                  ? "Optional note confirming no known allergies"
                  : "Enter fictional history observation"
              }
              value={statement}
              onChange={(e) => setStatement(e.target.value)}
            />
          </label>

          <div className="actions-row">
            <button type="submit" className="btn btn-primary" disabled={submitting}>
              {submitting ? "Submitting..." : "Submit unverified report"}
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
