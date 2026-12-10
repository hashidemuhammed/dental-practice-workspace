"use client";

import { useCallback, useEffect, useMemo, useState } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type { ActiveMembership, ActivePatientGrant, SessionPayload, StaffMember } from "../../lib/types";
import { AuditLogPanel } from "./AuditLogPanel";
import { AuthViews } from "./AuthViews";
import { ClinicAdminPanel } from "./ClinicAdminPanel";

type WorkspaceScopeOption =
  | {
      key: string;
      kind: "membership";
      clinicId: number;
      clinicCode: string;
      clinicName: string;
      capability: ActiveMembership["capability"];
      label: string;
    }
  | {
      key: string;
      kind: "patient";
      clinicId: number | null;
      clinicCode: string;
      clinicName: string;
      label: string;
    };

type WorkspaceClientProps = {
  initialSession: SessionPayload | null;
  initialSessionExpired: boolean;
};

export function WorkspaceClient({ initialSession, initialSessionExpired }: WorkspaceClientProps) {
  const [session, setSession] = useState<SessionPayload | null>(initialSession);
  const [sessionExpiredBanner, setSessionExpiredBanner] = useState(initialSessionExpired);
  const [selectedScopeKey, setSelectedScopeKey] = useState<string>("");
  const [staff, setStaff] = useState<StaffMember[]>([]);
  const [staffLoading, setStaffLoading] = useState(false);
  const [auditRefreshSignal, setAuditRefreshSignal] = useState(0);
  const [clinicalStatus, setClinicalStatus] = useState<string | null>(null);
  const [patientAccessStatus, setPatientAccessStatus] = useState<string | null>(null);
  const [accessDenied, setAccessDenied] = useState<{ status: number; message: string } | null>(null);
  const [refreshingSession, setRefreshingSession] = useState(false);

  const scopeOptions: WorkspaceScopeOption[] = useMemo(() => {
    if (!session) return [];

    const options: WorkspaceScopeOption[] = session.memberships.map((m) => ({
      key: `membership:${m.membershipId}`,
      kind: "membership",
      clinicId: m.clinicId,
      clinicCode: m.clinicCode,
      clinicName: m.clinicName,
      capability: m.capability,
      label:
        m.capability === "PlatformReviewer"
          ? `PlatformReviewer · Redacted Audit Scope`
          : `${m.clinicName} (${m.clinicCode}) · ${m.capability}`
    }));

    if (session.patientIdentity) {
      if (session.patientIdentity.clinicGrants.length > 0) {
        for (const grant of session.patientIdentity.clinicGrants) {
          options.push({
            key: `patient:${grant.grantId}`,
            kind: "patient",
            clinicId: grant.clinicId,
            clinicCode: grant.clinicCode,
            clinicName: grant.clinicName,
            label: `${grant.clinicName} (${grant.clinicCode}) · Patient Grant`
          });
        }
      } else if (options.length === 0) {
        options.push({
          key: "patient:self",
          kind: "patient",
          clinicId: null,
          clinicCode: "SELF",
          clinicName: "No clinic grants",
          label: "PatientIdentity · Self-registered (No clinic grants)"
        });
      }
    }

    return options;
  }, [session]);

  useEffect(() => {
    if (scopeOptions.length === 0) {
      setSelectedScopeKey("");
      return;
    }
    if (!scopeOptions.some((o) => o.key === selectedScopeKey)) {
      setSelectedScopeKey(scopeOptions[0]!.key);
    }
  }, [scopeOptions, selectedScopeKey]);

  const activeScope = scopeOptions.find((o) => o.key === selectedScopeKey) ?? null;

  const handleAccessDenied = useCallback((status: number, message: string) => {
    setAccessDenied({ status, message });
  }, []);

  const refreshSession = useCallback(async () => {
    setRefreshingSession(true);
    setAccessDenied(null);
    try {
      const response = await fetch("/api/web/proxy/session", { cache: "no-store" });
      if (response.status === 401) {
        setSession(null);
        setSessionExpiredBanner(true);
        return;
      }
      if (response.status === 403) {
        setAccessDenied({ status: 403, message: "Your account scope is currently denied or inactive." });
        return;
      }
      if (!response.ok) {
        setAccessDenied({ status: response.status, message: "Unable to verify active scope." });
        return;
      }
      const nextSession: SessionPayload = await response.json();
      setSession(nextSession);
      setSessionExpiredBanner(false);
    } finally {
      setRefreshingSession(false);
    }
  }, []);

  const loadClinicStaff = useCallback(
    async (clinicId: number) => {
      setStaffLoading(true);
      try {
        const response = await fetch(`/api/web/proxy/clinics/${clinicId}/staff`, {
          cache: "no-store"
        });
        if (response.status === 401 || response.status === 403) {
          setStaff([]);
          handleAccessDenied(response.status, "Clinic staff access denied or scope revoked.");
          return;
        }
        if (response.ok) {
          const rows: StaffMember[] = await response.json();
          setStaff(rows);
        }
      } finally {
        setStaffLoading(false);
      }
    },
    [handleAccessDenied]
  );

  useEffect(() => {
    setClinicalStatus(null);
    setPatientAccessStatus(null);

    if (
      activeScope &&
      activeScope.kind === "membership" &&
      (activeScope.capability === "ClinicAdmin" ||
        activeScope.capability === "Receptionist" ||
        activeScope.capability === "Dentist")
    ) {
      void loadClinicStaff(activeScope.clinicId);
    } else {
      setStaff([]);
    }
  }, [activeScope, loadClinicStaff]);

  async function handleLogout() {
    await fetch("/api/web/auth/logout", {
      method: "POST",
      headers: { "X-Requested-With": CSRF_HEADER_VALUE }
    });
    setSession(null);
    setStaff([]);
    setAccessDenied(null);
    setSessionExpiredBanner(false);
  }

  async function handleVerifyClinicalScope(clinicId: number) {
    setClinicalStatus(null);
    const response = await fetch(`/api/web/proxy/clinics/${clinicId}/clinical-access`, {
      cache: "no-store"
    });
    if (response.status === 401 || response.status === 403) {
      handleAccessDenied(response.status, "Clinical scope denied or revoked.");
      return;
    }
    if (response.ok) {
      setClinicalStatus("Clinical scope authorized for this clinic (chart workflows begin in P03).");
    }
  }

  async function handleVerifyPatientGrant(grant: ActivePatientGrant) {
    setPatientAccessStatus(null);
    const response = await fetch(`/api/web/proxy/clinics/${grant.clinicId}/patient-access`, {
      cache: "no-store"
    });
    if (response.status === 401 || response.status === 403) {
      handleAccessDenied(response.status, "Clinic patient grant has been revoked or denied.");
      return;
    }
    if (response.ok) {
      setPatientAccessStatus(`Active patient grant verified for ${grant.clinicName}.`);
    }
  }

  if (!session) {
    return (
      <AuthViews
        sessionExpiredBanner={sessionExpiredBanner}
        onAuthenticated={(next) => {
          setSession(next);
          setSessionExpiredBanner(false);
          setAccessDenied(null);
        }}
      />
    );
  }

  return (
    <div className="stack">
      <section aria-labelledby="identity-scope-heading">
        <div className="section-head">
          <div>
            <h2 id="identity-scope-heading">Active identity &amp; scope</h2>
            <p className="muted">
              Signed in as <strong>{session.principal.displayName}</strong> (<code>{session.principal.username}</code>)
            </p>
          </div>
          <div className="actions-row">
            <button
              type="button"
              className="btn btn-secondary"
              disabled={refreshingSession}
              onClick={() => void refreshSession()}
            >
              {refreshingSession ? "Verifying..." : "Refresh session / verify scope"}
            </button>
            <button type="button" className="btn btn-small" onClick={() => void handleLogout()}>
              Sign out
            </button>
          </div>
        </div>

        <div className="badges-row">
          {session.memberships.map((m) => (
            <span key={m.membershipId} className="badge badge-accent">
              {m.capability} · {m.clinicCode}
            </span>
          ))}
          {session.patientIdentity && (
            <span className="badge badge-neutral">
              PatientIdentity ({session.patientIdentity.clinicGrants.length} clinic grant{session.patientIdentity.clinicGrants.length === 1 ? "" : "s"})
            </span>
          )}
        </div>

        {scopeOptions.length > 0 && (
          <label className="field scope-picker">
            <span>Authorized workspace scope</span>
            <select
              value={selectedScopeKey}
              onChange={(e) => {
                setAccessDenied(null);
                setSelectedScopeKey(e.target.value);
              }}
            >
              {scopeOptions.map((option) => (
                <option key={option.key} value={option.key}>
                  {option.label}
                </option>
              ))}
            </select>
          </label>
        )}
      </section>

      {accessDenied && (
        <section className="alert alert-danger access-denied-panel" role="alert">
          <div>
            <h3>Access Denied / Scope Revoked (HTTP {accessDenied.status})</h3>
            <p>{accessDenied.message}</p>
          </div>
          <button
            type="button"
            className="btn btn-primary"
            disabled={refreshingSession}
            onClick={() => void refreshSession()}
          >
            {refreshingSession ? "Verifying..." : "Refresh session / verify scope"}
          </button>
        </section>
      )}

      {activeScope?.kind === "membership" && activeScope.capability === "ClinicAdmin" && (
        <>
          <ClinicAdminPanel
            clinicId={activeScope.clinicId}
            clinicName={activeScope.clinicName}
            staff={staff}
            staffLoading={staffLoading}
            onRefreshStaff={() => loadClinicStaff(activeScope.clinicId)}
            onAuditInvalidated={() => setAuditRefreshSignal((n) => n + 1)}
            onAccessDenied={handleAccessDenied}
          />
          <AuditLogPanel
            clinicId={activeScope.clinicId}
            isPlatformReviewer={false}
            refreshSignal={auditRefreshSignal}
            onAccessDenied={handleAccessDenied}
          />
        </>
      )}

      {activeScope?.kind === "membership" && activeScope.capability === "Receptionist" && (
        <section aria-labelledby="receptionist-heading">
          <div className="section-head">
            <div>
              <h2 id="receptionist-heading">Receptionist workspace · {activeScope.clinicName}</h2>
              <p className="muted">
                Read-only clinic staff roster. Receptionists do not modify clinic settings, staff capabilities, clinical charts, or audit logs.
              </p>
            </div>
            <button
              type="button"
              className="btn btn-small"
              disabled={staffLoading}
              onClick={() => void loadClinicStaff(activeScope.clinicId)}
            >
              {staffLoading ? "Refreshing..." : "Refresh roster"}
            </button>
          </div>
          <ReadOnlyStaffTable staff={staff} />
        </section>
      )}

      {activeScope?.kind === "membership" && activeScope.capability === "Dentist" && (
        <section aria-labelledby="dentist-heading">
          <div className="section-head">
            <div>
              <h2 id="dentist-heading">Dentist workspace · {activeScope.clinicName}</h2>
              <p className="muted">
                Clinical scope verified live against SQL Server. Clinic setup and audit logs remain restricted to ClinicAdmin.
              </p>
            </div>
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => void handleVerifyClinicalScope(activeScope.clinicId)}
            >
              Verify clinical scope
            </button>
          </div>
          {clinicalStatus && <p className="alert alert-success" role="status">{clinicalStatus}</p>}
          <ReadOnlyStaffTable staff={staff} />
        </section>
      )}

      {activeScope?.kind === "membership" && activeScope.capability === "PlatformReviewer" && (
        <AuditLogPanel
          clinicId={null}
          isPlatformReviewer={true}
          refreshSignal={auditRefreshSignal}
          onAccessDenied={handleAccessDenied}
        />
      )}

      {activeScope?.kind === "patient" && session.patientIdentity && (
        <section aria-labelledby="patient-heading">
          <h2 id="patient-heading">Patient workspace · {session.patientIdentity.fullName}</h2>
          <p className="muted">
            Normalized login: <code>{session.patientIdentity.normalizedLogin}</code>. Patient accounts have zero staff, administrative, audit, or chart-authoring permissions.
          </p>
          {session.patientIdentity.clinicGrants.length === 0 ? (
            <p className="alert alert-info">
              No active clinic patient grants are linked to this self-registered account yet.
            </p>
          ) : (
            <div className="stack-tight">
              <div className="table-scroll">
                <table>
                  <thead>
                    <tr>
                      <th>Clinic</th>
                      <th>Status</th>
                      <th>Granted (UTC)</th>
                      <th>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {session.patientIdentity.clinicGrants.map((grant) => (
                      <tr key={grant.grantId}>
                        <td>{grant.clinicName} ({grant.clinicCode})</td>
                        <td><span className="badge badge-success">{grant.status}</span></td>
                        <td><code>{new Date(grant.grantedAtUtc).toISOString()}</code></td>
                        <td>
                          <button
                            type="button"
                            className="btn btn-small"
                            onClick={() => void handleVerifyPatientGrant(grant)}
                          >
                            Verify clinic grant
                          </button>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              {patientAccessStatus && <p className="alert alert-success" role="status">{patientAccessStatus}</p>}
            </div>
          )}
        </section>
      )}
    </div>
  );
}

function ReadOnlyStaffTable({ staff }: { staff: StaffMember[] }) {
  return (
    <div className="table-scroll">
      <table>
        <thead>
          <tr>
            <th>Staff member</th>
            <th>Capability</th>
            <th>Status</th>
            <th>Dentist profile / hours</th>
          </tr>
        </thead>
        <tbody>
          {staff.map((member) => (
            <tr key={member.membershipId}>
              <td>
                <strong>{member.displayName}</strong>
                <div className="muted"><code>{member.username}</code></div>
              </td>
              <td><span className="badge badge-neutral">{member.capability}</span></td>
              <td>
                <span className={`badge ${member.revokedAtUtc ? "badge-danger" : "badge-success"}`}>
                  {member.revokedAtUtc ? "Revoked" : "Active"}
                </span>
              </td>
              <td>
                {member.dentistProfile
                  ? `${member.dentistProfile.licenseNumber} · ${member.dentistProfile.specialty} · ${member.dentistProfile.workingHoursJson}`
                  : "—"}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
