"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type {
  ActivePatientGrant,
  AppointmentItem,
  AvailableSlot,
  AvailableSlotsResponse,
  PatientSession,
  PublicClinicProjection
} from "../../lib/types";
import { PatientDocumentsPanel } from "./PatientDocumentsPanel";
import { PatientHistoryReportPanel } from "./PatientHistoryReportPanel";

export type PreselectedSlot = {
  clinicId: number;
  date: string;
  slot: AvailableSlot;
  nonce: number;
};

type PatientWorkspacePanelProps = {
  patientIdentity: PatientSession;
  publicClinics: PublicClinicProjection[];
  preselectedSlot: PreselectedSlot | null;
  onAccessDenied: (status: number, message: string) => void;
};

function getDefaultWeekdayDate(): string {
  const date = new Date();
  const day = date.getUTCDay();
  if (day === 6) date.setUTCDate(date.getUTCDate() + 2);
  if (day === 0) date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

function createIdempotencyKey(): string {
  if (typeof crypto !== "undefined" && typeof crypto.randomUUID === "function") {
    return crypto.randomUUID();
  }
  return `idem-${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

export function PatientWorkspacePanel({
  patientIdentity,
  publicClinics,
  preselectedSlot,
  onAccessDenied
}: PatientWorkspacePanelProps) {
  const [grantStatusMsg, setGrantStatusMsg] = useState<string | null>(null);

  const [clinicId, setClinicId] = useState<number>(
    patientIdentity.clinicGrants[0]?.clinicId ?? publicClinics[0]?.id ?? 1
  );
  const [dentistId, setDentistId] = useState<string>("");
  const [bookDate, setBookDate] = useState<string>(getDefaultWeekdayDate);
  const [reasonCode, setReasonCode] = useState<string>("ROUTINE_EXAM");
  const [slotsData, setSlotsData] = useState<AvailableSlotsResponse | null>(null);
  const [slotsLoading, setSlotsLoading] = useState(false);
  const [selectedSlotKey, setSelectedSlotKey] = useState<string>("");
  const [bookingPending, setBookingPending] = useState(false);

  const [appointments, setAppointments] = useState<AppointmentItem[]>([]);
  const [appointmentsLoading, setAppointmentsLoading] = useState(false);

  const [rescheduleTarget, setRescheduleTarget] = useState<AppointmentItem | null>(null);
  const [rescheduleDate, setRescheduleDate] = useState<string>(getDefaultWeekdayDate);
  const [rescheduleDentistId, setRescheduleDentistId] = useState<string>("");
  const [rescheduleReason, setRescheduleReason] = useState<string>("PATIENT_REQUEST");
  const [rescheduleSlots, setRescheduleSlots] = useState<AvailableSlotsResponse | null>(null);
  const [rescheduleSlotKey, setRescheduleSlotKey] = useState<string>("");
  const [rescheduleLoading, setRescheduleLoading] = useState(false);

  const [cancelTarget, setCancelTarget] = useState<AppointmentItem | null>(null);
  const [cancelReason, setCancelReason] = useState<string>("NO_LONGER_NEEDED");
  const [mutatingAppointment, setMutatingAppointment] = useState(false);

  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const [actionSuccess, setActionSuccess] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const selectedClinic = publicClinics.find((c) => c.id === clinicId) ?? publicClinics[0] ?? null;

  const loadMyAppointments = useCallback(async () => {
    setAppointmentsLoading(true);
    try {
      const response = await fetch("/api/web/proxy/appointments/mine", { cache: "no-store" });
      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Patient session denied or expired.");
        return;
      }
      if (response.ok) {
        const list: AppointmentItem[] = await response.json();
        setAppointments(list);
      }
    } finally {
      setAppointmentsLoading(false);
    }
  }, [onAccessDenied]);

  const loadBookingSlots = useCallback(
    async (targetClinicId: number, targetDate: string, targetDentistId: string) => {
      setSlotsLoading(true);
      try {
        const params = new URLSearchParams({ date: targetDate });
        if (targetDentistId.trim()) {
          params.set("dentistId", targetDentistId.trim());
        }
        const response = await fetch(
          `/api/web/proxy/clinics/${targetClinicId}/available-slots?${params.toString()}`,
          { cache: "no-store" }
        );
        if (response.ok) {
          const payload: AvailableSlotsResponse = await response.json();
          setSlotsData(payload);
          setSelectedSlotKey((prev) => {
            if (prev && payload.slots.some((s) => `${s.dentistId}|${s.startUtc}` === prev)) {
              return prev;
            }
            return payload.slots[0] ? `${payload.slots[0].dentistId}|${payload.slots[0].startUtc}` : "";
          });
        }
      } finally {
        setSlotsLoading(false);
      }
    },
    []
  );

  const loadRescheduleSlots = useCallback(
    async (targetClinicId: number, targetDate: string, targetDentistId: string) => {
      setRescheduleLoading(true);
      try {
        const params = new URLSearchParams({ date: targetDate });
        if (targetDentistId.trim()) {
          params.set("dentistId", targetDentistId.trim());
        }
        const response = await fetch(
          `/api/web/proxy/clinics/${targetClinicId}/available-slots?${params.toString()}`,
          { cache: "no-store" }
        );
        if (response.ok) {
          const payload: AvailableSlotsResponse = await response.json();
          setRescheduleSlots(payload);
          setRescheduleSlotKey(
            payload.slots[0] ? `${payload.slots[0].dentistId}|${payload.slots[0].startUtc}` : ""
          );
        }
      } finally {
        setRescheduleLoading(false);
      }
    },
    []
  );

  useEffect(() => {
    void loadMyAppointments();
  }, [loadMyAppointments]);

  useEffect(() => {
    void loadBookingSlots(clinicId, bookDate, dentistId);
  }, [clinicId, bookDate, dentistId, loadBookingSlots]);

  useEffect(() => {
    if (!preselectedSlot) return;
    setClinicId(preselectedSlot.clinicId);
    setDentistId(preselectedSlot.slot.dentistId);
    setBookDate(preselectedSlot.date);
    setSelectedSlotKey(`${preselectedSlot.slot.dentistId}|${preselectedSlot.slot.startUtc}`);
    setConflictBanner(null);
    setActionError(null);
  }, [preselectedSlot]);

  async function handleVerifyPatientGrant(grant: ActivePatientGrant) {
    setGrantStatusMsg(null);
    const response = await fetch(`/api/web/proxy/clinics/${grant.clinicId}/patient-access`, {
      cache: "no-store"
    });
    if (response.status === 401 || response.status === 403) {
      onAccessDenied(response.status, "Clinic patient grant has been revoked or denied.");
      return;
    }
    if (response.ok) {
      setGrantStatusMsg(`Active patient grant verified for ${grant.clinicName}.`);
    }
  }

  async function handleBookSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setConflictBanner(null);
    setActionSuccess(null);
    setActionError(null);

    const chosen = slotsData?.slots.find(
      (s) => `${s.dentistId}|${s.startUtc}` === selectedSlotKey
    );
    if (!chosen) {
      setActionError("Please load and select an open appointment slot.");
      return;
    }

    setBookingPending(true);
    try {
      const response = await fetch("/api/web/proxy/appointments", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "Idempotency-Key": createIdempotencyKey()
        },
        body: JSON.stringify({
          clinicId,
          dentistId: chosen.dentistId,
          startUtc: chosen.startUtc,
          endUtc: chosen.endUtc,
          reasonCode: reasonCode.trim() || "ROUTINE_EXAM"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Booking denied for the active patient scope.");
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Slot conflict (HTTP 409): That slot was just claimed or is no longer open. Available slots and your appointments have been refreshed."
        );
        await Promise.all([loadBookingSlots(clinicId, bookDate, dentistId), loadMyAppointments()]);
        return;
      }

      if (!response.ok) {
        setActionError("Unable to complete booking request.");
        return;
      }

      const created: AppointmentItem = await response.json();
      setActionSuccess(
        `Booked appointment with ${created.dentistName} at ${created.clinicName} (${created.localStart}).`
      );
      await Promise.all([loadBookingSlots(clinicId, bookDate, dentistId), loadMyAppointments()]);
    } catch {
      setActionError("Service unavailable while booking appointment.");
    } finally {
      setBookingPending(false);
    }
  }

  async function handleRescheduleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!rescheduleTarget) return;

    setConflictBanner(null);
    setActionSuccess(null);
    setActionError(null);

    const chosen = rescheduleSlots?.slots.find(
      (s) => `${s.dentistId}|${s.startUtc}` === rescheduleSlotKey
    );
    if (!chosen) {
      setActionError("Select a new open slot before submitting reschedule.");
      return;
    }

    setMutatingAppointment(true);
    try {
      const response = await fetch(`/api/web/proxy/appointments/${rescheduleTarget.id}/reschedule`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "Idempotency-Key": createIdempotencyKey()
        },
        body: JSON.stringify({
          expectedVersion: rescheduleTarget.version,
          startUtc: chosen.startUtc,
          endUtc: chosen.endUtc,
          dentistId: chosen.dentistId,
          reasonCode: rescheduleReason.trim() || "PATIENT_REQUEST"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Reschedule denied for the current scope.");
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Reschedule conflict (HTTP 409): The destination slot is occupied or the appointment version changed. Your original booking remains intact; slots and appointments have been refreshed."
        );
        await Promise.all([
          loadRescheduleSlots(rescheduleTarget.clinicId, rescheduleDate, rescheduleDentistId),
          loadBookingSlots(clinicId, bookDate, dentistId),
          loadMyAppointments()
        ]);
        return;
      }

      if (!response.ok) {
        setActionError("Unable to reschedule appointment.");
        return;
      }

      const updated: AppointmentItem = await response.json();
      setRescheduleTarget(null);
      setActionSuccess(
        `Rescheduled appointment to ${updated.localStart} (version v${updated.version}).`
      );
      await Promise.all([loadBookingSlots(clinicId, bookDate, dentistId), loadMyAppointments()]);
    } catch {
      setActionError("Service unavailable while rescheduling appointment.");
    } finally {
      setMutatingAppointment(false);
    }
  }

  async function handleCancelSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!cancelTarget) return;

    setConflictBanner(null);
    setActionSuccess(null);
    setActionError(null);
    setMutatingAppointment(true);

    try {
      const response = await fetch(`/api/web/proxy/appointments/${cancelTarget.id}/cancel`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "Idempotency-Key": createIdempotencyKey()
        },
        body: JSON.stringify({
          expectedVersion: cancelTarget.version,
          reasonCode: cancelReason.trim() || "NO_LONGER_NEEDED"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Cancellation denied for the current scope.");
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Version conflict (HTTP 409): The appointment was updated elsewhere. Appointments have been refreshed."
        );
        await loadMyAppointments();
        return;
      }

      if (!response.ok) {
        setActionError("Unable to cancel appointment.");
        return;
      }

      setCancelTarget(null);
      setActionSuccess("Appointment cancelled and slot released.");
      await Promise.all([loadBookingSlots(clinicId, bookDate, dentistId), loadMyAppointments()]);
    } catch {
      setActionError("Service unavailable while cancelling appointment.");
    } finally {
      setMutatingAppointment(false);
    }
  }

  return (
    <div className="stack">
      <section aria-labelledby="patient-heading">
        <h2 id="patient-heading">Patient workspace - {patientIdentity.fullName}</h2>
        <p className="muted">
          Normalized login: <code>{patientIdentity.normalizedLogin}</code>. Patient accounts can book, view, reschedule, and cancel their own appointments, with zero staff, admin, audit, or chart-authoring access.
        </p>
        {patientIdentity.clinicGrants.length === 0 ? (
          <p className="alert alert-info">
            No active clinic patient grants yet. Booking an appointment establishes your patient grant at that clinic.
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
                  {patientIdentity.clinicGrants.map((grant) => (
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
            {grantStatusMsg && <p className="alert alert-success" role="status">{grantStatusMsg}</p>}
          </div>
        )}
      </section>

      <PatientDocumentsPanel
        key={patientIdentity.patientIdentityId}
        patientIdentityId={patientIdentity.patientIdentityId}
        onAccessDenied={onAccessDenied}
      />

      {conflictBanner && (
        <div className="alert alert-danger" role="alert">
          <strong>Conflict recovery:</strong> {conflictBanner}
        </div>
      )}
      {actionSuccess && (
        <p className="alert alert-success" role="status">
          {actionSuccess}
        </p>
      )}
      {actionError && (
        <p className="alert alert-danger" role="alert">
          {actionError}
        </p>
      )}

      <section aria-labelledby="patient-book-heading">
        <div className="section-head">
          <div>
            <h2 id="patient-book-heading">Book an appointment</h2>
            <p className="muted">
              Clinic local timezone: <code>{selectedClinic?.timezone ?? "UTC"}</code>. Protected by idempotent slot claims.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-small"
            disabled={slotsLoading}
            onClick={() => void loadBookingSlots(clinicId, bookDate, dentistId)}
          >
            {slotsLoading ? "Refreshing..." : "Refresh slots"}
          </button>
        </div>

        <form onSubmit={handleBookSubmit} className="form-stack">
          <div className="grid-three">
            <label className="field">
              <span>Clinic</span>
              <select
                value={clinicId}
                onChange={(e) => {
                  const nextId = Number(e.target.value);
                  setClinicId(nextId);
                  setDentistId("");
                  setSelectedSlotKey("");
                }}
              >
                {publicClinics.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name} ({c.town})
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Dentist</span>
              <select
                value={dentistId}
                onChange={(e) => setDentistId(e.target.value)}
              >
                <option value="">Any clinic dentist</option>
                {(selectedClinic?.dentists ?? []).map((d) => (
                  <option key={d.dentistId} value={d.dentistId}>
                    {d.displayName} ({d.specialty})
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Date ({selectedClinic?.timezone ?? "UTC"})</span>
              <input
                type="date"
                required
                value={bookDate}
                onChange={(e) => setBookDate(e.target.value)}
              />
            </label>
          </div>

          <div className="grid-two">
            <label className="field">
              <span>Available slot ({slotsData?.localTimezone ?? selectedClinic?.timezone ?? "UTC"})</span>
              <select
                value={selectedSlotKey}
                onChange={(e) => setSelectedSlotKey(e.target.value)}
                required
              >
                {!slotsData || slotsData.slots.length === 0 ? (
                  <option value="">No open slots on this date</option>
                ) : (
                  slotsData.slots.map((slot) => (
                    <option key={`${slot.dentistId}|${slot.startUtc}`} value={`${slot.dentistId}|${slot.startUtc}`}>
                      {slot.displayTime} - {slot.dentistName} ({slot.specialty})
                    </option>
                  ))
                )}
              </select>
            </label>

            <label className="field">
              <span>Reason code</span>
              <select value={reasonCode} onChange={(e) => setReasonCode(e.target.value)}>
                <option value="ROUTINE_EXAM">ROUTINE_EXAM</option>
                <option value="HYGIENE_CLEANING">HYGIENE_CLEANING</option>
                <option value="URGENT_ASSESSMENT">URGENT_ASSESSMENT</option>
                <option value="FOLLOW_UP">FOLLOW_UP</option>
              </select>
            </label>
          </div>

          <div>
            <button
              type="submit"
              className="btn btn-primary"
              disabled={bookingPending || !selectedSlotKey}
            >
              {bookingPending ? "Booking..." : "Confirm booking"}
            </button>
          </div>
        </form>
      </section>

      <section aria-labelledby="my-appointments-heading">
        <div className="section-head">
          <div>
            <h2 id="my-appointments-heading">My appointments</h2>
            <p className="muted">
              Only your own appointments are shown. Each mutation uses optimistic versioning and an Idempotency-Key.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-small"
            disabled={appointmentsLoading}
            onClick={() => void loadMyAppointments()}
          >
            {appointmentsLoading ? "Refreshing..." : "Refresh appointments"}
          </button>
        </div>

        {appointments.length === 0 ? (
          <p className="muted">You have no appointments yet.</p>
        ) : (
          <div className="stack-tight">
            {appointments.map((appt) => (
              <article key={appt.id} className="subpanel stack-tight">
                <div className="section-head">
                  <div>
                    <h3>{appt.clinicName} - {appt.dentistName}</h3>
                    <p className="muted">
                      Local time (<code>{appt.localTimezone}</code>): <strong>{appt.localStart}</strong> to <strong>{appt.localEnd}</strong>
                    </p>
                    {appt.rescheduledFromStartUtc && (
                      <p className="muted">
                        Rescheduled from prior slot (v{appt.rescheduledFromVersion}): <code>{appt.rescheduledFromStartUtc}</code>
                      </p>
                    )}
                  </div>
                  <div className="badges-row">
                    <span className={`badge ${statusBadgeClass(appt.status)}`}>{appt.status}</span>
                    <span className="badge badge-neutral">v{appt.version}</span>
                    {appt.reasonCode && <span className="badge badge-accent">{appt.reasonCode}</span>}
                  </div>
                </div>

                {appt.status === "Booked" && (
                  <div className="actions-row">
                    <button
                      type="button"
                      className="btn btn-small"
                      onClick={() => {
                        setCancelTarget(null);
                        setRescheduleTarget(appt);
                        const localDate = appt.localStart.slice(0, 10);
                        setRescheduleDate(localDate);
                        setRescheduleDentistId(appt.dentistId);
                        void loadRescheduleSlots(appt.clinicId, localDate, appt.dentistId);
                      }}
                    >
                      Reschedule
                    </button>
                    <button
                      type="button"
                      className="btn btn-small btn-danger"
                      onClick={() => {
                        setRescheduleTarget(null);
                        setCancelTarget(appt);
                      }}
                    >
                      Cancel appointment
                    </button>
                  </div>
                )}

                {rescheduleTarget?.id === appt.id && (
                  <form onSubmit={handleRescheduleSubmit} className="subpanel form-stack">
                    <h4>Reschedule appointment (expected v{appt.version})</h4>
                    <div className="grid-three">
                      <label className="field">
                        <span>New date ({appt.localTimezone})</span>
                        <input
                          type="date"
                          required
                          value={rescheduleDate}
                          onChange={(e) => {
                            const nextDate = e.target.value;
                            setRescheduleDate(nextDate);
                            void loadRescheduleSlots(appt.clinicId, nextDate, rescheduleDentistId);
                          }}
                        />
                      </label>
                      <label className="field">
                        <span>Dentist</span>
                        <select
                          value={rescheduleDentistId}
                          onChange={(e) => {
                            const nextDentist = e.target.value;
                            setRescheduleDentistId(nextDentist);
                            void loadRescheduleSlots(appt.clinicId, rescheduleDate, nextDentist);
                          }}
                        >
                          {(publicClinics.find((c) => c.id === appt.clinicId)?.dentists ?? []).map((d) => (
                            <option key={d.dentistId} value={d.dentistId}>
                              {d.displayName}
                            </option>
                          ))}
                        </select>
                      </label>
                      <label className="field">
                        <span>Reason code</span>
                        <input
                          type="text"
                          required
                          value={rescheduleReason}
                          onChange={(e) => setRescheduleReason(e.target.value)}
                        />
                      </label>
                    </div>
                    <label className="field">
                      <span>New open slot</span>
                      <select
                        value={rescheduleSlotKey}
                        onChange={(e) => setRescheduleSlotKey(e.target.value)}
                        required
                      >
                        {rescheduleLoading ? (
                          <option value="">Loading open slots...</option>
                        ) : !rescheduleSlots || rescheduleSlots.slots.length === 0 ? (
                          <option value="">No open slots on selected date</option>
                        ) : (
                          rescheduleSlots.slots.map((s) => (
                            <option key={`${s.dentistId}|${s.startUtc}`} value={`${s.dentistId}|${s.startUtc}`}>
                              {s.displayTime} - {s.dentistName}
                            </option>
                          ))
                        )}
                      </select>
                    </label>
                    <div className="actions-row">
                      <button
                        type="submit"
                        className="btn btn-primary"
                        disabled={mutatingAppointment || !rescheduleSlotKey}
                      >
                        {mutatingAppointment ? "Rescheduling..." : "Confirm reschedule"}
                      </button>
                      <button
                        type="button"
                        className="btn btn-small"
                        onClick={() => setRescheduleTarget(null)}
                      >
                        Dismiss
                      </button>
                    </div>
                  </form>
                )}

                {cancelTarget?.id === appt.id && (
                  <form onSubmit={handleCancelSubmit} className="subpanel form-stack">
                    <h4>Cancel appointment (expected v{appt.version})</h4>
                    <label className="field">
                      <span>Cancellation reason code</span>
                      <select value={cancelReason} onChange={(e) => setCancelReason(e.target.value)}>
                        <option value="NO_LONGER_NEEDED">NO_LONGER_NEEDED</option>
                        <option value="UNABLE_TO_ATTEND">UNABLE_TO_ATTEND</option>
                        <option value="SCHEDULE_CONFLICT">SCHEDULE_CONFLICT</option>
                      </select>
                    </label>
                    <div className="actions-row">
                      <button type="submit" className="btn btn-danger" disabled={mutatingAppointment}>
                        {mutatingAppointment ? "Cancelling..." : "Confirm cancel"}
                      </button>
                      <button type="button" className="btn btn-small" onClick={() => setCancelTarget(null)}>
                        Keep appointment
                      </button>
                    </div>
                  </form>
                )}

                {appt.history.length > 0 && (
                  <details>
                    <summary className="harness-summary">Appointment event history ({appt.history.length})</summary>
                    <div className="table-scroll harness-body">
                      <table>
                        <thead>
                          <tr>
                            <th>Time (UTC)</th>
                            <th>Event</th>
                            <th>Transition</th>
                            <th>Reason</th>
                          </tr>
                        </thead>
                        <tbody>
                          {appt.history.map((evt) => (
                            <tr key={evt.id}>
                              <td><code>{new Date(evt.occurredAtUtc).toISOString()}</code></td>
                              <td><code>{evt.eventType}</code></td>
                              <td>{evt.fromStatus ?? "None"} -&gt; {evt.toStatus} (v{evt.newVersion})</td>
                              <td>{evt.reasonCode ?? "-"}</td>
                            </tr>
                          ))}
                        </tbody>
                      </table>
                    </div>
                  </details>
                )}
              </article>
            ))}
          </div>
        )}
      </section>

      <PatientHistoryReportPanel onAccessDenied={onAccessDenied} />
    </div>
  );
}

function statusBadgeClass(status: AppointmentItem["status"]): string {
  switch (status) {
    case "Booked":
      return "badge-accent";
    case "CheckedIn":
    case "Completed":
      return "badge-success";
    case "Cancelled":
    case "NoShow":
      return "badge-danger";
    default:
      return "badge-neutral";
  }
}
