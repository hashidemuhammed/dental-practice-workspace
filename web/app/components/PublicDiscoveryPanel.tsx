"use client";

import { useMemo, useState, type FormEvent } from "react";
import type { AvailableSlot, AvailableSlotsResponse, PublicClinicProjection } from "../../lib/types";

type TransientCoordinates = {
  lat: number;
  lng: number;
  sourceLabel: string;
};

type PublicDiscoveryPanelProps = {
  initialClinics: PublicClinicProjection[];
  canBookAsPatient: boolean;
  onSelectSlotToBook?: (clinic: PublicClinicProjection, date: string, slot: AvailableSlot) => void;
};

function getDefaultWeekdayDate(): string {
  const date = new Date();
  const day = date.getUTCDay();
  if (day === 6) date.setUTCDate(date.getUTCDate() + 2);
  if (day === 0) date.setUTCDate(date.getUTCDate() + 1);
  return date.toISOString().slice(0, 10);
}

function isValidCoordinates(lat: number, lng: number): boolean {
  return (
    Number.isFinite(lat) &&
    Number.isFinite(lng) &&
    lat >= -90 &&
    lat <= 90 &&
    lng >= -180 &&
    lng <= 180
  );
}

function haversineKm(lat1: number, lon1: number, lat2: number, lon2: number): number {
  const toRad = (deg: number) => (deg * Math.PI) / 180;
  const earthRadiusKm = 6371;
  const dLat = toRad(lat2 - lat1);
  const dLon = toRad(lon2 - lon1);
  const a =
    Math.sin(dLat / 2) * Math.sin(dLat / 2) +
    Math.cos(toRad(lat1)) * Math.cos(toRad(lat2)) * Math.sin(dLon / 2) * Math.sin(dLon / 2);
  const c = 2 * Math.atan2(Math.sqrt(a), Math.sqrt(1 - a));
  return earthRadiusKm * c;
}

export function PublicDiscoveryPanel({
  initialClinics,
  canBookAsPatient,
  onSelectSlotToBook
}: PublicDiscoveryPanelProps) {
  const [townQuery, setTownQuery] = useState("");
  const [clinics, setClinics] = useState<PublicClinicProjection[]>(initialClinics);
  const [searching, setSearching] = useState(false);
  const [searchError, setSearchError] = useState<string | null>(null);

  // Strictly transient in-memory coordinates; never persisted or sent to any server.
  const [transientCoords, setTransientCoords] = useState<TransientCoordinates | null>(null);
  const [locationNotice, setLocationNotice] = useState<string | null>(null);
  const [locating, setLocating] = useState(false);

  const [selectedClinicId, setSelectedClinicId] = useState<number>(initialClinics[0]?.id ?? 1);
  const [slotDate, setSlotDate] = useState<string>(getDefaultWeekdayDate);
  const [slotDentistId, setSlotDentistId] = useState<string>("");
  const [slotsData, setSlotsData] = useState<AvailableSlotsResponse | null>(null);
  const [slotsLoading, setSlotsLoading] = useState(false);
  const [slotsError, setSlotsError] = useState<string | null>(null);

  async function runTownSearch(townValue: string) {
    setSearching(true);
    setSearchError(null);

    try {
      const params = new URLSearchParams();
      if (townValue.trim().length > 0) {
        params.set("town", townValue.trim());
      }
      const queryString = params.toString();
      const url = queryString
        ? `/api/web/proxy/public/clinics?${queryString}`
        : "/api/web/proxy/public/clinics";

      const response = await fetch(url, { cache: "no-store" });
      if (!response.ok) {
        setSearchError("Unable to load synthetic clinic directory.");
        return;
      }

      const list: PublicClinicProjection[] = await response.json();
      setClinics(list);
      if (list.length > 0 && !list.some((c) => c.id === selectedClinicId)) {
        setSelectedClinicId(list[0]!.id);
        setSlotDentistId("");
        setSlotsData(null);
      }
    } catch {
      setSearchError("Clinic discovery service is unreachable.");
    } finally {
      setSearching(false);
    }
  }

  function handleSearchSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    void runTownSearch(townQuery);
  }

  function applyTransientCoordinates(lat: number, lng: number, sourceLabel: string) {
    if (!isValidCoordinates(lat, lng)) {
      setTransientCoords(null);
      setLocationNotice("Received out-of-bounds coordinates. Town search remains available.");
      return;
    }

    setTransientCoords({ lat, lng, sourceLabel });
    setLocationNotice(
      `Sorted transiently in-browser from ${sourceLabel} (approximate distance only; zero coordinates stored or transmitted).`
    );
  }

  function handleLocationFailure(kind: "denied" | "timeout" | "unavailable") {
    setTransientCoords(null);
    setLocating(false);

    if (kind === "denied") {
      setLocationNotice(
        "Location permission denied. Town search and slot viewing remain fully available; no coordinates were stored or sent."
      );
      return;
    }

    if (kind === "timeout") {
      setLocationNotice(
        "Location lookup timed out. Town search and slot viewing remain fully available; no coordinates were stored or sent."
      );
      return;
    }

    setLocationNotice(
      "Browser geolocation API is unavailable. Town search and slot viewing remain fully available; no coordinates were stored or sent."
    );
  }

  function handleUseMyLocationClick() {
    if (typeof navigator === "undefined" || !("geolocation" in navigator)) {
      handleLocationFailure("unavailable");
      return;
    }

    setLocating(true);
    setLocationNotice(null);

    navigator.geolocation.getCurrentPosition(
      (position) => {
        setLocating(false);
        applyTransientCoordinates(
          position.coords.latitude,
          position.coords.longitude,
          "browser geolocation"
        );
      },
      (error) => {
        if (error.code === error.PERMISSION_DENIED) {
          handleLocationFailure("denied");
        } else if (error.code === error.TIMEOUT) {
          handleLocationFailure("timeout");
        } else {
          handleLocationFailure("unavailable");
        }
      },
      { enableHighAccuracy: false, timeout: 6000, maximumAge: 0 }
    );
  }

  const displayedClinics = useMemo(() => {
    const items = clinics.map((clinic) => {
      const distanceKm = transientCoords
        ? haversineKm(transientCoords.lat, transientCoords.lng, clinic.latitude, clinic.longitude)
        : null;
      return { clinic, distanceKm };
    });

    if (transientCoords) {
      items.sort((a, b) => (a.distanceKm ?? 0) - (b.distanceKm ?? 0));
    }

    return items;
  }, [clinics, transientCoords]);

  async function loadAvailableSlots(clinicId: number, dateValue: string, dentistValue: string) {
    setSlotsLoading(true);
    setSlotsError(null);

    try {
      const params = new URLSearchParams({ date: dateValue });
      if (dentistValue.trim()) {
        params.set("dentistId", dentistValue.trim());
      }

      const response = await fetch(
        `/api/web/proxy/clinics/${clinicId}/available-slots?${params.toString()}`,
        { cache: "no-store" }
      );

      if (!response.ok) {
        setSlotsData(null);
        setSlotsError("Unable to load open slots for the selected clinic and date.");
        return;
      }

      const payload: AvailableSlotsResponse = await response.json();
      setSlotsData(payload);
    } catch {
      setSlotsData(null);
      setSlotsError("Slot availability service is unreachable.");
    } finally {
      setSlotsLoading(false);
    }
  }

  const selectedClinic = clinics.find((c) => c.id === selectedClinicId) ?? clinics[0] ?? null;

  return (
    <section aria-labelledby="public-discovery-heading">
      <div className="section-head">
        <div>
          <h2 id="public-discovery-heading">Public clinic discovery &amp; open slots</h2>
          <p className="muted">
            Search synthetic clinics by town and inspect approved slot availability. Public endpoints never expose staff logins or patient records.
          </p>
        </div>
        <span className="badge badge-neutral">Public discovery</span>
      </div>

      <form onSubmit={handleSearchSubmit} className="actions-row subpanel">
        <label className="field discovery-search-field">
          <span>Search by town</span>
          <input
            type="text"
            value={townQuery}
            onChange={(e) => setTownQuery(e.target.value)}
            placeholder="e.g. Northbridge or Southport"
          />
        </label>
        <div className="actions-row discovery-search-buttons">
          <button type="submit" className="btn btn-primary" disabled={searching}>
            {searching ? "Searching..." : "Search clinics"}
          </button>
          <button
            type="button"
            className="btn btn-small"
            disabled={searching}
            onClick={() => {
              setTownQuery("");
              void runTownSearch("");
            }}
          >
            Show all
          </button>
        </div>
      </form>

      <div className="subpanel stack-tight">
        <div className="actions-row">
          <button
            type="button"
            className="btn btn-secondary"
            disabled={locating}
            onClick={handleUseMyLocationClick}
          >
            {locating ? "Checking browser location..." : "Use my location"}
          </button>
          {transientCoords && (
            <button
              type="button"
              className="btn btn-small"
              onClick={() => {
                setTransientCoords(null);
                setLocationNotice("Cleared transient distance sorting.");
              }}
            >
              Clear transient location
            </button>
          )}
          <span className="muted">
            Used transiently in your browser to sort synthetic clinics by approximate distance; never stored or sent to any server.
          </span>
        </div>

        {locationNotice && (
          <p className="alert alert-info" role="status">
            {locationNotice}
          </p>
        )}

        <details>
          <summary className="harness-summary">Location test harness (synthetic)</summary>
          <div className="stack-tight harness-body">
            <p className="muted">
              Deterministic browser controls for testing bounded on-device Haversine sorting and failure fallbacks without physical GPS hardware:
            </p>
            <div className="actions-row">
              <button
                type="button"
                className="btn btn-small"
                onClick={() => applyTransientCoordinates(53.8, -1.55, "synthetic preset Near Northbridge Clinic A (53.80, -1.55)")}
              >
                Near Northbridge Clinic A (53.80, -1.55)
              </button>
              <button
                type="button"
                className="btn btn-small"
                onClick={() => applyTransientCoordinates(53.65, -3.01, "synthetic preset Near Southport Clinic B (53.65, -3.01)")}
              >
                Near Southport Clinic B (53.65, -3.01)
              </button>
              <button
                type="button"
                className="btn btn-small btn-danger"
                onClick={() => handleLocationFailure("denied")}
              >
                Simulate permission denied
              </button>
              <button
                type="button"
                className="btn btn-small btn-danger"
                onClick={() => handleLocationFailure("timeout")}
              >
                Simulate timeout
              </button>
              <button
                type="button"
                className="btn btn-small btn-danger"
                onClick={() => handleLocationFailure("unavailable")}
              >
                Simulate unavailable API
              </button>
            </div>
          </div>
        </details>
      </div>

      {searchError && (
        <p className="alert alert-danger" role="alert">
          {searchError}
        </p>
      )}

      {displayedClinics.length === 0 ? (
        <p className="muted">No synthetic clinics matched that town query.</p>
      ) : (
        <div className="grid-two">
          {displayedClinics.map(({ clinic, distanceKm }) => (
            <article key={clinic.id} className="subpanel stack-tight">
              <div className="section-head">
                <div>
                  <h3>{clinic.name}</h3>
                  <p className="muted">
                    Town: <strong>{clinic.town}</strong> | Code: <code>{clinic.code}</code>
                  </p>
                </div>
                <div className="badges-row">
                  <span className="badge badge-accent">{clinic.timezone}</span>
                  {distanceKm !== null && (
                    <span className="badge badge-success">~{distanceKm.toFixed(1)} km</span>
                  )}
                </div>
              </div>

              {clinic.dentists.length === 0 ? (
                <p className="muted">No active dentists listed.</p>
              ) : (
                <ul className="dentist-list">
                  {clinic.dentists.map((d) => (
                    <li key={d.dentistId}>
                      <strong>{d.displayName}</strong> - {d.specialty}
                    </li>
                  ))}
                </ul>
              )}

              <div>
                <button
                  type="button"
                  className="btn btn-small"
                  onClick={() => {
                    setSelectedClinicId(clinic.id);
                    setSlotDentistId("");
                    void loadAvailableSlots(clinic.id, slotDate, "");
                  }}
                >
                  View open slots
                </button>
              </div>
            </article>
          ))}
        </div>
      )}

      {selectedClinic && (
        <div className="subpanel stack-tight">
          <div className="section-head">
            <div>
              <h3>Open slots - {selectedClinic.name}</h3>
              <p className="muted">
                Clinic local timezone: <code>{selectedClinic.timezone}</code>
              </p>
            </div>
            <span className="badge badge-neutral">{selectedClinic.town}</span>
          </div>

          <div className="grid-three">
            <label className="field">
              <span>Clinic</span>
              <select
                value={selectedClinic.id}
                onChange={(e) => {
                  const nextId = Number(e.target.value);
                  setSelectedClinicId(nextId);
                  setSlotDentistId("");
                  setSlotsData(null);
                }}
              >
                {clinics.map((c) => (
                  <option key={c.id} value={c.id}>
                    {c.name} ({c.town})
                  </option>
                ))}
              </select>
            </label>
            <label className="field">
              <span>Date ({selectedClinic.timezone})</span>
              <input
                type="date"
                value={slotDate}
                onChange={(e) => setSlotDate(e.target.value)}
              />
            </label>
            <label className="field">
              <span>Dentist filter</span>
              <select
                value={slotDentistId}
                onChange={(e) => setSlotDentistId(e.target.value)}
              >
                <option value="">All clinic dentists</option>
                {selectedClinic.dentists.map((d) => (
                  <option key={d.dentistId} value={d.dentistId}>
                    {d.displayName} ({d.specialty})
                  </option>
                ))}
              </select>
            </label>
          </div>

          <div className="actions-row">
            <button
              type="button"
              className="btn btn-primary"
              disabled={slotsLoading}
              onClick={() => void loadAvailableSlots(selectedClinic.id, slotDate, slotDentistId)}
            >
              {slotsLoading ? "Loading slots..." : "Load available slots"}
            </button>
          </div>

          {slotsError && (
            <p className="alert alert-danger" role="alert">
              {slotsError}
            </p>
          )}

          {slotsData && (
            slotsData.slots.length === 0 ? (
              <p className="muted">
                No open slots available on {slotsData.date} ({slotsData.localTimezone}). Try a weekday such as Monday-Friday.
              </p>
            ) : (
              <div className="table-scroll">
                <table>
                  <thead>
                    <tr>
                      <th>Local time ({slotsData.localTimezone})</th>
                      <th>Dentist</th>
                      <th>Specialty</th>
                      <th>Action</th>
                    </tr>
                  </thead>
                  <tbody>
                    {slotsData.slots.map((slot) => (
                      <tr key={`${slot.dentistId}-${slot.startUtc}`}>
                        <td><code>{slot.displayTime}</code></td>
                        <td>{slot.dentistName}</td>
                        <td>{slot.specialty}</td>
                        <td>
                          {canBookAsPatient && onSelectSlotToBook ? (
                            <button
                              type="button"
                              className="btn btn-small"
                              onClick={() => onSelectSlotToBook(selectedClinic, slotsData.date, slot)}
                            >
                              Select to book
                            </button>
                          ) : (
                            <span className="muted">Sign in as patient or receptionist to book</span>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )
          )}
        </div>
      )}
    </section>
  );
}
