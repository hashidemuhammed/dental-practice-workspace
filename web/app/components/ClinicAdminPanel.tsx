"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type { CareGrantItem, ClinicSettingsResponse, StaffMember } from "../../lib/types";

type ClinicAdminPanelProps = {
  clinicId: number;
  clinicName: string;
  staff: StaffMember[];
  staffLoading: boolean;
  onRefreshStaff: () => Promise<void>;
  onAuditInvalidated: () => void;
  onAccessDenied: (status: number, message: string) => void;
};

export function ClinicAdminPanel({
  clinicId,
  clinicName,
  staff,
  staffLoading,
  onRefreshStaff,
  onAuditInvalidated,
  onAccessDenied
}: ClinicAdminPanelProps) {
  const [name, setName] = useState(clinicName);
  const [town, setTown] = useState(clinicId === 1 ? "Northbridge" : clinicId === 2 ? "Southport" : "");
  const [timezone, setTimezone] = useState("Europe/London");
  const [settingsJson, setSettingsJson] = useState('{"appointmentSlotMinutes":30,"allowSelfRegistration":true}');
  const [workingHoursByPrincipal, setWorkingHoursByPrincipal] = useState<Record<string, string>>({});
  const [settingsVersion, setSettingsVersion] = useState<ClinicSettingsResponse | null>(null);
  const [settingsStatus, setSettingsStatus] = useState<string | null>(null);
  const [settingsError, setSettingsError] = useState<string | null>(null);
  const [savingSettings, setSavingSettings] = useState(false);

  const [targetMemberId, setTargetMemberId] = useState("");
  const [assignCapability, setAssignCapability] = useState<"Receptionist" | "Dentist">("Receptionist");
  const [licenseNumber, setLicenseNumber] = useState("");
  const [specialty, setSpecialty] = useState("General Dentistry");
  const [dentistHoursJson, setDentistHoursJson] = useState('{"mon":"09:00-17:00"}');
  const [staffStatus, setStaffStatus] = useState<string | null>(null);
  const [staffError, setStaffError] = useState<string | null>(null);
  const [mutatingStaff, setMutatingStaff] = useState(false);

  const [probeMessage, setProbeMessage] = useState<string | null>(null);

  const [careGrants, setCareGrants] = useState<CareGrantItem[]>([]);
  const [careGrantRegId, setCareGrantRegId] = useState("");
  const [careGrantDentistId, setCareGrantDentistId] = useState("");
  const [careGrantStatus, setCareGrantStatus] = useState<string | null>(null);
  const [careGrantError, setCareGrantError] = useState<string | null>(null);
  const [mutatingCareGrant, setMutatingCareGrant] = useState(false);

  const loadCareGrants = useCallback(async () => {
    try {
      const response = await fetch(`/api/web/proxy/clinics/${clinicId}/care-grants`, { cache: "no-store" });
      if (!response.ok) return;
      const list: CareGrantItem[] = await response.json();
      setCareGrants(list);
    } catch {
      // Non-fatal
    }
  }, [clinicId]);

  useEffect(() => {
    void loadCareGrants();
  }, [loadCareGrants]);

  useEffect(() => {
    setName(clinicName);
    setTown(clinicId === 1 ? "Northbridge" : clinicId === 2 ? "Southport" : "");
    setTimezone("Europe/London");
    setSettingsVersion(null);
    setSettingsStatus(null);
    setSettingsError(null);
    setStaffStatus(null);
    setStaffError(null);
    setProbeMessage(null);
  }, [clinicId, clinicName]);

  useEffect(() => {
    const nextHours: Record<string, string> = {};
    for (const member of staff) {
      if (member.dentistProfile) {
        nextHours[member.principalId] = member.dentistProfile.workingHoursJson;
      }
    }
    setWorkingHoursByPrincipal(nextHours);

    const firstStaff = staff[0];
    if (firstStaff && !targetMemberId) {
      setTargetMemberId(firstStaff.principalId);
    }
  }, [staff, targetMemberId]);

  const uniqueStaffPrincipals = Array.from(
    new Map(staff.map((s) => [s.principalId, s])).values()
  );

  const clinicDentists = Array.from(
    new Map(
      staff
        .filter((s) => s.dentistProfile !== null)
        .map((s) => [s.principalId, s])
    ).values()
  );

  async function handleSaveSettings(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setSettingsError(null);
    setSettingsStatus(null);

    try {
      JSON.parse(settingsJson);
      for (const hours of Object.values(workingHoursByPrincipal)) {
        JSON.parse(hours);
      }
    } catch {
      setSettingsError("Settings JSON and all dentist working hours must be valid JSON.");
      return;
    }

    setSavingSettings(true);
    try {
      const dentistWorkingHours = clinicDentists.map((member) => ({
        principalId: member.principalId,
        workingHoursJson: workingHoursByPrincipal[member.principalId] ?? member.dentistProfile?.workingHoursJson ?? "{}"
      }));

      const response = await fetch(`/api/web/proxy/clinics/${clinicId}/settings`, {
        method: "PUT",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify({
          name,
          town,
          timezone,
          settingsJson,
          dentistWorkingHours
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Clinic settings update denied for the current scope.");
        return;
      }

      if (!response.ok) {
        setSettingsError("Could not update clinic settings.");
        return;
      }

      const updated: ClinicSettingsResponse = await response.json();
      setSettingsVersion(updated);
      setName(updated.name);
      setTown(updated.town);
      setTimezone(updated.timezone);
      setSettingsJson(updated.settingsJson);
      setSettingsStatus(`Saved ClinicSettingsVersion v${updated.version}.`);
      await onRefreshStaff();
      onAuditInvalidated();
    } catch {
      setSettingsError("Service unavailable while saving clinic settings.");
    } finally {
      setSavingSettings(false);
    }
  }

  async function mutateStaffCapability(
    memberId: string,
    capability: "Receptionist" | "Dentist",
    action: "assign" | "revoke",
    includeDentistDetails: boolean
  ) {
    setStaffError(null);
    setStaffStatus(null);
    setMutatingStaff(true);

    try {
      if (includeDentistDetails && capability === "Dentist") {
        try {
          JSON.parse(dentistHoursJson);
        } catch {
          setStaffError("Working hours must be valid JSON.");
          setMutatingStaff(false);
          return;
        }
      }

      const body = includeDentistDetails && capability === "Dentist" && action === "assign"
        ? {
            capability,
            action,
            licenseNumber: licenseNumber.trim() || undefined,
            specialty: specialty.trim() || undefined,
            workingHoursJson: dentistHoursJson.trim() || "{}"
          }
        : { capability, action };

      const response = await fetch(`/api/web/proxy/clinics/${clinicId}/staff/${memberId}`, {
        method: "PATCH",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify(body)
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Staff capability update denied for the current scope.");
        return;
      }

      if (!response.ok) {
        setStaffError(
          response.status === 404
            ? "Target staff record was not found in this clinic."
            : "Staff capability update could not be completed."
        );
        return;
      }

      const updated: StaffMember = await response.json();
      setStaffStatus(
        action === "assign"
          ? `Assigned ${updated.capability} to ${updated.displayName}.`
          : `Revoked ${updated.capability} from ${updated.displayName}.`
      );
      await onRefreshStaff();
      onAuditInvalidated();
    } catch {
      setStaffError("Service unavailable while updating staff capability.");
    } finally {
      setMutatingStaff(false);
    }
  }

  async function handleAssignSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!targetMemberId.trim()) {
      setStaffError("Select or enter a target staff principal ID.");
      return;
    }
    await mutateStaffCapability(targetMemberId.trim(), assignCapability, "assign", true);
  }

  async function handleClinicalBoundaryCheck() {
    setProbeMessage(null);
    try {
      const response = await fetch(`/api/web/proxy/clinics/${clinicId}/clinical-access`, {
        cache: "no-store"
      });
      if (response.status === 401 || response.status === 403) {
        setProbeMessage("Verified: Backend denied clinical chart scope (HTTP 403) and logged a redacted audit event.");
        onAuditInvalidated();
        onAccessDenied(response.status, "ClinicAdmin holds zero clinical chart permissions.");
        return;
      }
      setProbeMessage(`Unexpected status: HTTP ${response.status}`);
    } catch {
      setProbeMessage("Unable to verify clinical boundary.");
    }
  }

  return (
    <div className="stack">
      <div className="alert alert-info" role="note">
        <div>
          <strong>Clinical boundary:</strong> ClinicAdmin configures clinic settings and staff capabilities only and has <strong>zero clinical chart permissions</strong>.
        </div>
        <button type="button" className="btn btn-small" onClick={handleClinicalBoundaryCheck}>
          Verify clinical denial (403)
        </button>
      </div>
      {probeMessage && <p className="muted" role="status">{probeMessage}</p>}

      <section aria-labelledby="clinic-settings-heading">
        <div className="section-head">
          <h2 id="clinic-settings-heading">Clinic setup &amp; dentist working hours</h2>
          <span className="badge badge-accent">
            {settingsVersion ? `ClinicSettingsVersion v${settingsVersion.version}` : "Versioned on save"}
          </span>
        </div>

        <form onSubmit={handleSaveSettings} className="form-stack">
          <div className="grid-three">
            <label className="field">
              <span>Clinic name</span>
              <input type="text" required value={name} onChange={(e) => setName(e.target.value)} />
            </label>
            <label className="field">
              <span>Town</span>
              <input type="text" required value={town} onChange={(e) => setTown(e.target.value)} />
            </label>
            <label className="field">
              <span>Timezone</span>
              <input type="text" required value={timezone} onChange={(e) => setTimezone(e.target.value)} />
            </label>
          </div>

          <label className="field">
            <span>Clinic settings JSON</span>
            <textarea
              rows={3}
              required
              value={settingsJson}
              onChange={(e) => setSettingsJson(e.target.value)}
            />
          </label>

          {clinicDentists.length > 0 && (
            <div className="stack-tight">
              <h3>Dentist working hours</h3>
              {clinicDentists.map((dentist) => (
                <label key={dentist.principalId} className="field">
                  <span>
                    {dentist.displayName} ({dentist.dentistProfile?.licenseNumber})
                  </span>
                  <input
                    type="text"
                    value={workingHoursByPrincipal[dentist.principalId] ?? "{}"}
                    onChange={(e) =>
                      setWorkingHoursByPrincipal((prev) => ({
                        ...prev,
                        [dentist.principalId]: e.target.value
                      }))
                    }
                  />
                </label>
              ))}
            </div>
          )}

          {settingsError && <p className="alert alert-danger" role="alert">{settingsError}</p>}
          {settingsStatus && <p className="alert alert-success" role="status">{settingsStatus}</p>}

          <div className="actions-row">
            <button type="submit" className="btn btn-primary" disabled={savingSettings}>
              {savingSettings ? "Saving..." : "Save clinic settings"}
            </button>
            {settingsVersion && (
              <span className="muted">
                Saved at {new Date(settingsVersion.createdAtUtc).toISOString()}
              </span>
            )}
          </div>
        </form>
      </section>

      <section aria-labelledby="staff-mgmt-heading">
        <div className="section-head">
          <h2 id="staff-mgmt-heading">Staff capabilities ({clinicName})</h2>
          <button type="button" className="btn btn-small" onClick={() => void onRefreshStaff()} disabled={staffLoading}>
            {staffLoading ? "Refreshing..." : "Refresh staff"}
          </button>
        </div>

        <form onSubmit={handleAssignSubmit} className="form-stack subpanel">
          <h3>Assign Receptionist or Dentist capability</h3>
          <div className="grid-two">
            <label className="field">
              <span>Clinic staff principal</span>
              <select
                value={targetMemberId}
                onChange={(e) => setTargetMemberId(e.target.value)}
              >
                {uniqueStaffPrincipals.map((s) => (
                  <option key={s.principalId} value={s.principalId}>
                    {s.displayName} ({s.username})
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Capability</span>
              <select
                value={assignCapability}
                onChange={(e) => setAssignCapability(e.target.value as "Receptionist" | "Dentist")}
              >
                <option value="Receptionist">Receptionist</option>
                <option value="Dentist">Dentist</option>
              </select>
            </label>
          </div>

          {assignCapability === "Dentist" && (
            <div className="grid-three">
              <label className="field">
                <span>License number (optional)</span>
                <input
                  type="text"
                  value={licenseNumber}
                  onChange={(e) => setLicenseNumber(e.target.value)}
                  placeholder="DEN-A-1002"
                />
              </label>
              <label className="field">
                <span>Specialty</span>
                <input
                  type="text"
                  value={specialty}
                  onChange={(e) => setSpecialty(e.target.value)}
                />
              </label>
              <label className="field">
                <span>Working hours JSON</span>
                <input
                  type="text"
                  value={dentistHoursJson}
                  onChange={(e) => setDentistHoursJson(e.target.value)}
                />
              </label>
            </div>
          )}

          <div>
            <button type="submit" className="btn btn-primary" disabled={mutatingStaff}>
              {mutatingStaff ? "Updating..." : "Assign capability"}
            </button>
          </div>
        </form>

        {staffError && <p className="alert alert-danger" role="alert">{staffError}</p>}
        {staffStatus && <p className="alert alert-success" role="status">{staffStatus}</p>}

        <div className="table-scroll">
          <table>
            <thead>
              <tr>
                <th>Staff member</th>
                <th>Capability</th>
                <th>Status</th>
                <th>Dentist profile</th>
                <th>Actions</th>
              </tr>
            </thead>
            <tbody>
              {staff.map((member) => {
                const isMutableCapability =
                  member.capability === "Receptionist" || member.capability === "Dentist";
                const isRevoked = member.revokedAtUtc !== null;

                return (
                  <tr key={member.membershipId}>
                    <td>
                      <strong>{member.displayName}</strong>
                      <div className="muted"><code>{member.username}</code></div>
                    </td>
                    <td><span className="badge badge-neutral">{member.capability}</span></td>
                    <td>
                      <span className={`badge ${isRevoked ? "badge-danger" : "badge-success"}`}>
                        {isRevoked ? "Revoked" : "Active"}
                      </span>
                    </td>
                    <td>
                      {member.dentistProfile
                        ? `${member.dentistProfile.licenseNumber} | ${member.dentistProfile.specialty}`
                        : "-"}
                    </td>
                    <td>
                      {isMutableCapability ? (
                        isRevoked ? (
                          <button
                            type="button"
                            className="btn btn-small"
                            disabled={mutatingStaff}
                            onClick={() =>
                              void mutateStaffCapability(
                                member.membershipId,
                                member.capability as "Receptionist" | "Dentist",
                                "assign",
                                false
                              )
                            }
                          >
                            Reassign
                          </button>
                        ) : (
                          <button
                            type="button"
                            className="btn btn-small btn-danger"
                            disabled={mutatingStaff}
                            onClick={() =>
                              void mutateStaffCapability(
                                member.membershipId,
                                member.capability as "Receptionist" | "Dentist",
                                "revoke",
                                false
                              )
                            }
                          >
                            Revoke
                          </button>
                        )
                      ) : (
                        <span className="muted">Locked role</span>
                      )}
                    </td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      </section>

      <section aria-labelledby="care-grants-heading">
        <div className="section-head">
          <div>
            <h2 id="care-grants-heading">Care Access Grants (ClinicAdmin Provisioning)</h2>
            <p className="muted">
              Grant or revoke direct-care chart access for a clinic dentist. ClinicAdmin sees grant metadata only and has zero clinical chart read access.
            </p>
          </div>
          <button type="button" className="btn btn-small" onClick={() => void loadCareGrants()}>
            Refresh grants
          </button>
        </div>

        {careGrantStatus && <p className="alert alert-success" role="status">{careGrantStatus}</p>}
        {careGrantError && <p className="alert alert-danger" role="alert">{careGrantError}</p>}

        <form
          onSubmit={async (e) => {
            e.preventDefault();
            setMutatingCareGrant(true);
            setCareGrantStatus(null);
            setCareGrantError(null);
            try {
              const resp = await fetch(`/api/web/proxy/clinics/${clinicId}/care-grants`, {
                method: "POST",
                headers: {
                  "Content-Type": "application/json",
                  "X-Requested-With": CSRF_HEADER_VALUE
                },
                body: JSON.stringify({
                  patientRegistrationId: careGrantRegId.trim(),
                  dentistProfileId: careGrantDentistId.trim(),
                  purpose: "direct_care"
                })
              });
              if (resp.status === 401 || resp.status === 403) {
                onAccessDenied(resp.status, "Care grant creation denied for current scope.");
                return;
              }
              if (!resp.ok) {
                const err = (await resp.json().catch(() => null)) as { error?: string } | null;
                setCareGrantError(`Unable to create care grant (${err?.error ?? `HTTP ${resp.status}`}).`);
                return;
              }
              setCareGrantStatus("Created direct_care ClinicPatientCareGrant.");
              setCareGrantRegId("");
              onAuditInvalidated();
              await loadCareGrants();
            } catch {
              setCareGrantError("Service unavailable while creating care grant.");
            } finally {
              setMutatingCareGrant(false);
            }
          }}
          className="form-stack subpanel"
        >
          <div className="grid-two">
            <label className="field">
              <span>PatientRegistration ID</span>
              <input
                type="text"
                required
                placeholder="UUID from reception registration"
                value={careGrantRegId}
                onChange={(e) => setCareGrantRegId(e.target.value)}
              />
            </label>
            <label className="field">
              <span>Dentist profile</span>
              <select
                value={careGrantDentistId}
                onChange={(e) => setCareGrantDentistId(e.target.value)}
                required
              >
                <option value="">Select clinic dentist</option>
                {clinicDentists.map((d) => (
                  <option key={d.dentistProfile!.id} value={d.dentistProfile!.id}>
                    {d.displayName} ({d.dentistProfile!.licenseNumber})
                  </option>
                ))}
              </select>
            </label>
          </div>
          <div className="actions-row">
            <button type="submit" className="btn btn-primary" disabled={mutatingCareGrant}>
              {mutatingCareGrant ? "Granting..." : "Grant direct_care access"}
            </button>
          </div>
        </form>

        {careGrants.length === 0 ? (
          <p className="muted">No care grants found for clinic #{clinicId}.</p>
        ) : (
          <div className="table-scroll">
            <table>
              <thead>
                <tr>
                  <th>ChartRef</th>
                  <th>DentistProfile</th>
                  <th>Purpose</th>
                  <th>Status</th>
                  <th>Actions</th>
                </tr>
              </thead>
              <tbody>
                {careGrants.map((grant) => (
                  <tr key={grant.grantId}>
                    <td><code>{grant.chartRef}</code></td>
                    <td><code>{grant.dentistProfileId}</code></td>
                    <td><code>{grant.purpose}</code></td>
                    <td>
                      <span className={`badge ${grant.status === "Active" ? "badge-success" : "badge-danger"}`}>
                        {grant.status} (v{grant.version})
                      </span>
                    </td>
                    <td>
                      {grant.status === "Active" ? (
                        <button
                          type="button"
                          className="btn btn-small btn-danger"
                          disabled={mutatingCareGrant}
                          onClick={async () => {
                            setMutatingCareGrant(true);
                            setCareGrantStatus(null);
                            setCareGrantError(null);
                            try {
                              const resp = await fetch(
                                `/api/web/proxy/clinics/${clinicId}/care-grants/${grant.grantId}/revoke`,
                                {
                                  method: "POST",
                                  headers: { "X-Requested-With": CSRF_HEADER_VALUE }
                                }
                              );
                              if (resp.status === 401 || resp.status === 403) {
                                onAccessDenied(resp.status, "Care grant revocation denied.");
                                return;
                              }
                              if (!resp.ok) {
                                setCareGrantError("Unable to revoke care grant.");
                                return;
                              }
                              setCareGrantStatus(`Revoked care grant for ${grant.chartRef}.`);
                              onAuditInvalidated();
                              await loadCareGrants();
                            } finally {
                              setMutatingCareGrant(false);
                            }
                          }}
                        >
                          Revoke
                        </button>
                      ) : (
                        <span className="muted">Revoked</span>
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
      </section>
    </div>
  );
}
