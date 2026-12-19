"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type { ClinicPatientSummary, PatientDemographics } from "../../lib/types";

type ClinicPatientRosterPanelProps = {
  clinicId: number;
  clinicName: string;
  clinicPatients: ClinicPatientSummary[];
  onAccessDenied: (status: number, message: string) => void;
};

export function ClinicPatientRosterPanel({
  clinicId,
  clinicName,
  clinicPatients,
  onAccessDenied
}: ClinicPatientRosterPanelProps) {
  const [roster, setRoster] = useState<PatientDemographics[]>([]);
  const [loading, setLoading] = useState(false);
  const [selectedDemographics, setSelectedDemographics] = useState<PatientDemographics | null>(null);
  const [chartRef, setChartRef] = useState("");
  const [fullName, setFullName] = useState("");
  const [dateOfBirth, setDateOfBirth] = useState("");
  const [operationalPhone, setOperationalPhone] = useState("");
  const [linkedPatientIdentityId, setLinkedPatientIdentityId] = useState("");
  const [submitting, setSubmitting] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadRoster = useCallback(async () => {
    setLoading(true);
    setErrorMessage(null);
    try {
      const response = await fetch(`/api/web/proxy/clinic-patients?clinicId=${clinicId}`, {
        cache: "no-store"
      });
      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Clinic patient roster access denied.");
        return;
      }
      if (!response.ok) {
        setErrorMessage("Unable to load clinic patient roster.");
        return;
      }
      const data: PatientDemographics[] = await response.json();
      setRoster(data);
    } catch {
      setErrorMessage("Service unavailable while loading clinic patient roster.");
    } finally {
      setLoading(false);
    }
  }, [clinicId, onAccessDenied]);

  useEffect(() => {
    setSelectedDemographics(null);
    void loadRoster();
  }, [loadRoster]);

  async function handleRegisterSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSubmitting(true);
    setStatusMessage(null);
    setErrorMessage(null);

    try {
      const response = await fetch("/api/web/proxy/clinic-patients?purpose=operational_registration", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify({
          clinicId,
          chartRef: chartRef.trim(),
          fullName: fullName.trim(),
          dateOfBirth: dateOfBirth.trim() ? dateOfBirth.trim() : null,
          operationalPhone: operationalPhone.trim() ? operationalPhone.trim() : null,
          patientIdentityId: linkedPatientIdentityId.trim() ? linkedPatientIdentityId.trim() : null,
          purpose: "operational_registration"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Patient registration denied for current scope.");
        return;
      }

      if (!response.ok) {
        const body = (await response.json().catch(() => null)) as { error?: string } | null;
        setErrorMessage(`Unable to register clinic patient (${body?.error ?? `HTTP ${response.status}`}).`);
        return;
      }

      const created: PatientDemographics = await response.json();
      setStatusMessage(`Registered fictional patient ${created.fullName} (${created.chartRef}).`);
      setChartRef("");
      setFullName("");
      setDateOfBirth("");
      setOperationalPhone("");
      setLinkedPatientIdentityId("");
      setSelectedDemographics(created);
      await loadRoster();
    } catch {
      setErrorMessage("Service unavailable while registering clinic patient.");
    } finally {
      setSubmitting(false);
    }
  }

  async function handleInspectDemographics(registrationId: string) {
    setErrorMessage(null);
    try {
      const response = await fetch(
        `/api/web/proxy/clinic-patients/${registrationId}/demographics?purpose=operational_lookup`,
        { cache: "no-store" }
      );
      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Operational demographics access denied.");
        return;
      }
      if (!response.ok) {
        setErrorMessage("Unable to load operational demographics.");
        return;
      }
      const data: PatientDemographics = await response.json();
      setSelectedDemographics(data);
    } catch {
      setErrorMessage("Service unavailable while loading operational demographics.");
    }
  }

  return (
    <section aria-labelledby="clinic-roster-heading">
      <div className="section-head">
        <div>
          <h2 id="clinic-roster-heading">Clinic patient registration &amp; operational roster - {clinicName}</h2>
          <p className="muted">
            Operational demographics only (ChartRef, name, date of birth, phone). Clinical chart text and allergy records are never exposed to reception.
          </p>
        </div>
        <button type="button" className="btn btn-small" onClick={() => void loadRoster()} disabled={loading}>
          {loading ? "Refreshing..." : "Refresh roster"}
        </button>
      </div>

      {statusMessage && <p className="alert alert-success" role="status">{statusMessage}</p>}
      {errorMessage && <p className="alert alert-danger" role="alert">{errorMessage}</p>}

      <form onSubmit={handleRegisterSubmit} className="form-stack subpanel">
        <h3>Register fictional clinic patient</h3>
        <div className="grid-three">
          <label className="field">
            <span>Chart reference</span>
            <input
              type="text"
              required
              placeholder="CHART-A-0002"
              value={chartRef}
              onChange={(e) => setChartRef(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Full name (fictional)</span>
            <input
              type="text"
              required
              placeholder="Jordan Ellis"
              value={fullName}
              onChange={(e) => setFullName(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Date of birth (optional)</span>
            <input
              type="date"
              value={dateOfBirth}
              onChange={(e) => setDateOfBirth(e.target.value)}
            />
          </label>
        </div>

        <div className="grid-two">
          <label className="field">
            <span>Operational phone (fictional, optional)</span>
            <input
              type="text"
              placeholder="555-0199"
              value={operationalPhone}
              onChange={(e) => setOperationalPhone(e.target.value)}
            />
          </label>
          <label className="field">
            <span>Link existing PatientIdentity (optional)</span>
            <select
              value={linkedPatientIdentityId}
              onChange={(e) => setLinkedPatientIdentityId(e.target.value)}
            >
              <option value="">Unlinked operational record</option>
              {clinicPatients.map((p) => (
                <option key={p.patientIdentityId} value={p.patientIdentityId}>
                  {p.fullName} ({p.normalizedLogin})
                </option>
              ))}
            </select>
          </label>
        </div>

        <div className="actions-row">
          <button type="submit" className="btn btn-primary" disabled={submitting}>
            {submitting ? "Registering..." : "Register clinic patient"}
          </button>
        </div>
      </form>

      {roster.length === 0 ? (
        <p className="muted">No operational patient registrations found for clinic #{clinicId}.</p>
      ) : (
        <div className="table-scroll">
          <table>
            <thead>
              <tr>
                <th>ChartRef</th>
                <th>Full name</th>
                <th>DOB</th>
                <th>Phone</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {roster.map((item) => (
                <tr key={item.id}>
                  <td><code>{item.chartRef}</code></td>
                  <td><strong>{item.fullName}</strong></td>
                  <td>{item.dateOfBirth ?? "-"}</td>
                  <td>{item.operationalPhone ?? "-"}</td>
                  <td>
                    <button
                      type="button"
                      className="btn btn-small"
                      onClick={() => void handleInspectDemographics(item.id)}
                    >
                      Operational summary
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {selectedDemographics && (
        <div className="subpanel">
          <h3>Operational demographics summary</h3>
          <p className="muted">
            <strong>{selectedDemographics.fullName}</strong> (<code>{selectedDemographics.chartRef}</code>) | DOB:{" "}
            {selectedDemographics.dateOfBirth ?? "Not provided"} | Phone:{" "}
            {selectedDemographics.operationalPhone ?? "Not provided"} | Record ID:{" "}
            <code>{selectedDemographics.id}</code>
          </p>
        </div>
      )}
    </section>
  );
}
