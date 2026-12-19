"use client";

import { useCallback, useEffect, useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type {
  AppointmentItem,
  AvailableSlotsResponse,
  ClinicPatientSummary,
  PublicClinicProjection,
  ReceptionQueueItem,
  ReceptionQueueResponse,
  StaffMember
} from "../../lib/types";
import { ClinicPatientRosterPanel } from "./ClinicPatientRosterPanel";

type ReceptionWorkspacePanelProps = {
  clinicId: number;
  clinicName: string;
  clinicProjection: PublicClinicProjection | null;
  staff: StaffMember[];
  staffLoading: boolean;
  onRefreshStaff: () => Promise<void>;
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

export function ReceptionWorkspacePanel({
  clinicId,
  clinicName,
  clinicProjection,
  staff,
  staffLoading,
  onRefreshStaff,
  onAccessDenied
}: ReceptionWorkspacePanelProps) {
  const [selectedDate, setSelectedDate] = useState<string>(getDefaultWeekdayDate);
  const [queue, setQueue] = useState<ReceptionQueueResponse | null>(null);
  const [queueLoading, setQueueLoading] = useState(false);

  const [patients, setPatients] = useState<ClinicPatientSummary[]>([]);
  const [selectedPatientId, setSelectedPatientId] = useState<string>("");
  const [slotsData, setSlotsData] = useState<AvailableSlotsResponse | null>(null);
  const [slotsLoading, setSlotsLoading] = useState(false);
  const [selectedSlotKey, setSelectedSlotKey] = useState<string>("");
  const [reasonCode, setReasonCode] = useState<string>("RECEPTION_BOOKING");
  const [bookingPending, setBookingPending] = useState(false);
  const [checkingInId, setCheckingInId] = useState<string | null>(null);

  const [conflictBanner, setConflictBanner] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);
  const [errorMessage, setErrorMessage] = useState<string | null>(null);

  const loadQueue = useCallback(
    async (targetClinicId: number, targetDate: string) => {
      setQueueLoading(true);
      try {
        const params = new URLSearchParams({
          clinicId: String(targetClinicId),
          date: targetDate
        });
        const response = await fetch(`/api/web/proxy/reception/queue?${params.toString()}`, {
          cache: "no-store"
        });

        if (response.status === 401 || response.status === 403) {
          setQueue(null);
          onAccessDenied(response.status, "Reception queue access denied for the current clinic scope.");
          return;
        }

        if (response.ok) {
          const payload: ReceptionQueueResponse = await response.json();
          setQueue(payload);
        }
      } finally {
        setQueueLoading(false);
      }
    },
    [onAccessDenied]
  );

  const loadPatients = useCallback(
    async (targetClinicId: number) => {
      const response = await fetch(`/api/web/proxy/reception/patients?clinicId=${targetClinicId}`, {
        cache: "no-store"
      });
      if (response.status === 401 || response.status === 403) {
        setPatients([]);
        onAccessDenied(response.status, "Clinic patient list access denied.");
        return;
      }
      if (response.ok) {
        const list: ClinicPatientSummary[] = await response.json();
        setPatients(list);
        setSelectedPatientId((prev) =>
          prev && list.some((p) => p.patientIdentityId === prev)
            ? prev
            : (list[0]?.patientIdentityId ?? "")
        );
      }
    },
    [onAccessDenied]
  );

  const loadSlots = useCallback(async (targetClinicId: number, targetDate: string) => {
    setSlotsLoading(true);
    try {
      const response = await fetch(
        `/api/web/proxy/clinics/${targetClinicId}/available-slots?date=${encodeURIComponent(targetDate)}`,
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
  }, []);

  useEffect(() => {
    setConflictBanner(null);
    setStatusMessage(null);
    setErrorMessage(null);
    void Promise.all([
      loadQueue(clinicId, selectedDate),
      loadPatients(clinicId),
      loadSlots(clinicId, selectedDate)
    ]);
  }, [clinicId, selectedDate, loadQueue, loadPatients, loadSlots]);

  async function handleReceptionBookSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setConflictBanner(null);
    setStatusMessage(null);
    setErrorMessage(null);

    if (!selectedPatientId.trim()) {
      setErrorMessage("Select a patient in this clinic scope before booking.");
      return;
    }

    const chosen = slotsData?.slots.find(
      (s) => `${s.dentistId}|${s.startUtc}` === selectedSlotKey
    );
    if (!chosen) {
      setErrorMessage("Select an open dentist slot before booking.");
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
          patientIdentityId: selectedPatientId.trim(),
          startUtc: chosen.startUtc,
          endUtc: chosen.endUtc,
          reasonCode: reasonCode.trim() || "RECEPTION_BOOKING"
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Receptionist booking denied for this clinic.");
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Slot conflict (HTTP 409): That slot was just claimed. Available slots and the reception queue have been refreshed."
        );
        await Promise.all([loadSlots(clinicId, selectedDate), loadQueue(clinicId, selectedDate)]);
        return;
      }

      if (!response.ok) {
        setErrorMessage("Unable to complete reception desk booking.");
        return;
      }

      const created: AppointmentItem = await response.json();
      setStatusMessage(
        `Booked ${created.patientName} with ${created.dentistName} at ${created.localStart}.`
      );
      await Promise.all([loadSlots(clinicId, selectedDate), loadQueue(clinicId, selectedDate)]);
    } catch {
      setErrorMessage("Service unavailable while creating reception booking.");
    } finally {
      setBookingPending(false);
    }
  }

  async function handleCheckIn(item: ReceptionQueueItem) {
    setConflictBanner(null);
    setStatusMessage(null);
    setErrorMessage(null);
    setCheckingInId(item.appointmentId);

    try {
      const response = await fetch(`/api/web/proxy/appointments/${item.appointmentId}/check-in`, {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "Idempotency-Key": createIdempotencyKey()
        },
        body: JSON.stringify({
          expectedVersion: item.version
        })
      });

      if (response.status === 401 || response.status === 403) {
        onAccessDenied(response.status, "Check-in denied for this clinic.");
        return;
      }

      if (response.status === 409) {
        setConflictBanner(
          "Stale appointment version (HTTP 409): Queue state changed elsewhere. Live reception queue has been refreshed."
        );
        await loadQueue(clinicId, selectedDate);
        return;
      }

      if (!response.ok) {
        setErrorMessage("Unable to check in appointment.");
        return;
      }

      const updated: AppointmentItem = await response.json();
      setStatusMessage(
        `Checked in ${updated.patientName} (status: ${updated.status}, version: v${updated.version}).`
      );
      await loadQueue(clinicId, selectedDate);
    } catch {
      setErrorMessage("Service unavailable while checking in appointment.");
    } finally {
      setCheckingInId(null);
    }
  }

  const timezoneLabel = queue?.localTimezone ?? slotsData?.localTimezone ?? clinicProjection?.timezone ?? "UTC";

  return (
    <div className="stack">
      {conflictBanner && (
        <div className="alert alert-danger" role="alert">
          <strong>Conflict recovery:</strong> {conflictBanner}
        </div>
      )}
      {statusMessage && (
        <p className="alert alert-success" role="status">
          {statusMessage}
        </p>
      )}
      {errorMessage && (
        <p className="alert alert-danger" role="alert">
          {errorMessage}
        </p>
      )}

      <section aria-labelledby="reception-desk-heading">
        <div className="section-head">
          <div>
            <h2 id="reception-desk-heading">Reception calendar &amp; desk booking - {clinicName}</h2>
            <p className="muted">
              Clinic local timezone: <code>{timezoneLabel}</code>. Scoped strictly to clinic #{clinicId}.
            </p>
          </div>
          <div className="actions-row">
            <label className="field">
              <span>Queue &amp; slot date</span>
              <input
                type="date"
                value={selectedDate}
                onChange={(e) => setSelectedDate(e.target.value)}
              />
            </label>
          </div>
        </div>

        <form onSubmit={handleReceptionBookSubmit} className="form-stack subpanel">
          <h3>Book appointment at reception desk</h3>
          <div className="grid-three">
            <label className="field">
              <span>Clinic patient</span>
              <select
                value={selectedPatientId}
                onChange={(e) => setSelectedPatientId(e.target.value)}
                required
              >
                {patients.length === 0 ? (
                  <option value="">No active clinic patient grants</option>
                ) : (
                  patients.map((p) => (
                    <option key={p.patientIdentityId} value={p.patientIdentityId}>
                      {p.fullName} ({p.normalizedLogin})
                    </option>
                  ))
                )}
              </select>
            </label>
            <label className="field">
              <span>Open dentist slot ({timezoneLabel})</span>
              <select
                value={selectedSlotKey}
                onChange={(e) => setSelectedSlotKey(e.target.value)}
                required
              >
                {slotsLoading ? (
                  <option value="">Loading slots...</option>
                ) : !slotsData || slotsData.slots.length === 0 ? (
                  <option value="">No open slots on {selectedDate}</option>
                ) : (
                  slotsData.slots.map((slot) => (
                    <option key={`${slot.dentistId}|${slot.startUtc}`} value={`${slot.dentistId}|${slot.startUtc}`}>
                      {slot.displayTime} - {slot.dentistName}
                    </option>
                  ))
                )}
              </select>
            </label>
            <label className="field">
              <span>Reason code</span>
              <select value={reasonCode} onChange={(e) => setReasonCode(e.target.value)}>
                <option value="RECEPTION_BOOKING">RECEPTION_BOOKING</option>
                <option value="ROUTINE_EXAM">ROUTINE_EXAM</option>
                <option value="URGENT_CARE">URGENT_CARE</option>
                <option value="FOLLOW_UP">FOLLOW_UP</option>
              </select>
            </label>
          </div>

          <div className="actions-row">
            <button
              type="submit"
              className="btn btn-primary"
              disabled={bookingPending || !selectedPatientId || !selectedSlotKey}
            >
              {bookingPending ? "Booking..." : "Book for patient"}
            </button>
            <button
              type="button"
              className="btn btn-small"
              disabled={slotsLoading}
              onClick={() => void loadSlots(clinicId, selectedDate)}
            >
              {slotsLoading ? "Refreshing..." : "Refresh slots"}
            </button>
          </div>
        </form>
      </section>

      <section aria-labelledby="reception-queue-heading">
        <div className="section-head">
          <div>
            <h2 id="reception-queue-heading">Live reception queue ({selectedDate})</h2>
            <p className="muted">
              Ordered deterministically by local start time in <code>{timezoneLabel}</code>.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-small"
            disabled={queueLoading}
            onClick={() => void loadQueue(clinicId, selectedDate)}
          >
            {queueLoading ? "Refreshing..." : "Refresh queue"}
          </button>
        </div>

        {!queue || queue.items.length === 0 ? (
          <p className="muted">No appointments scheduled for {selectedDate} in {clinicName}.</p>
        ) : (
          <div className="stack-tight">
            {queue.items.map((item) => (
              <article key={item.appointmentId} className="subpanel stack-tight">
                <div className="section-head">
                  <div>
                    <h3>{item.patientName} - {item.dentistName}</h3>
                    <p className="muted">
                      Local time: <strong>{item.localStart}</strong> to <strong>{item.localEnd}</strong>
                    </p>
                    {item.rescheduledFromStartUtc && (
                      <p className="muted">
                        Rescheduled from v{item.rescheduledFromVersion}: <code>{item.rescheduledFromStartUtc}</code>
                      </p>
                    )}
                  </div>
                  <div className="actions-row">
                    <span className={`badge ${queueBadgeClass(item.status)}`}>{item.status}</span>
                    <span className="badge badge-neutral">v{item.version}</span>
                    {item.status === "Booked" && (
                      <button
                        type="button"
                        className="btn btn-primary btn-small"
                        disabled={checkingInId === item.appointmentId}
                        onClick={() => void handleCheckIn(item)}
                      >
                        {checkingInId === item.appointmentId ? "Checking in..." : "Check in"}
                      </button>
                    )}
                  </div>
                </div>

                {item.history.length > 0 && (
                  <details>
                    <summary className="harness-summary">Audit trail ({item.history.length} event{item.history.length === 1 ? "" : "s"})</summary>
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
                          {item.history.map((evt) => (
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

      <ClinicPatientRosterPanel
        clinicId={clinicId}
        clinicName={clinicName}
        clinicPatients={patients}
        onAccessDenied={onAccessDenied}
      />

      <section aria-labelledby="reception-roster-heading">
        <div className="section-head">
          <div>
            <h2 id="reception-roster-heading">Clinic staff roster - {clinicName}</h2>
            <p className="muted">
              Read-only staff view. Receptionists do not modify clinic settings, staff capabilities, clinical charts, or audit logs.
            </p>
          </div>
          <button
            type="button"
            className="btn btn-small"
            disabled={staffLoading}
            onClick={() => void onRefreshStaff()}
          >
            {staffLoading ? "Refreshing..." : "Refresh roster"}
          </button>
        </div>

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
                      ? `${member.dentistProfile.licenseNumber} | ${member.dentistProfile.specialty} | ${member.dentistProfile.workingHoursJson}`
                      : "-"}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </section>
    </div>
  );
}

function queueBadgeClass(status: ReceptionQueueItem["status"]): string {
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
