import { cookies } from "next/headers";
import { getApiOrigin, SESSION_COOKIE_NAME } from "../lib/api-config";
import type { FoundationSummary, PublicClinicProjection, SessionPayload } from "../lib/types";
import { WorkspaceClient } from "./components/WorkspaceClient";

export const dynamic = "force-dynamic";

async function loadSummary(): Promise<FoundationSummary | null> {
  try {
    const response = await fetch(new URL("/api/v1/foundation/summary", getApiOrigin()), {
      cache: "no-store",
      signal: AbortSignal.timeout(4500)
    });
    if (!response.ok) return null;
    const data: FoundationSummary = await response.json();
    return data.status === "ready" && Number.isInteger(data.sampleClinicCount) ? data : null;
  } catch {
    return null;
  }
}

async function loadPublicClinics(): Promise<PublicClinicProjection[]> {
  try {
    const response = await fetch(new URL("/api/v1/public/clinics", getApiOrigin()), {
      cache: "no-store",
      signal: AbortSignal.timeout(4500)
    });
    if (!response.ok) return [];
    return await response.json();
  } catch {
    return [];
  }
}

async function loadInitialSession(): Promise<{
  session: SessionPayload | null;
  expired: boolean;
}> {
  const cookieStore = await cookies();
  const token = cookieStore.get(SESSION_COOKIE_NAME)?.value;
  if (!token) {
    return { session: null, expired: false };
  }

  try {
    const response = await fetch(new URL("/api/v1/session", getApiOrigin()), {
      headers: { Authorization: `Bearer ${token}` },
      cache: "no-store",
      signal: AbortSignal.timeout(4500)
    });

    if (response.status === 401) {
      return { session: null, expired: true };
    }
    if (!response.ok) {
      return { session: null, expired: false };
    }

    const session: SessionPayload = await response.json();
    return { session, expired: false };
  } catch {
    return { session: null, expired: false };
  }
}

export default async function Page() {
  const [summary, initialAuth, publicClinics] = await Promise.all([
    loadSummary(),
    loadInitialSession(),
    loadPublicClinics()
  ]);

  return (
    <main>
      <h1>Practice workspace</h1>
      {summary ? (
        <section aria-labelledby="runtime-status-heading">
          <div className="section-head">
            <h2 id="runtime-status-heading">Runtime status</h2>
            <span className="badge badge-success">Ready | {summary.mode}</span>
          </div>
          <dl className="summary-grid">
            <div>
              <dt>Database schema</dt>
              <dd>{summary.schemaVersion}</dd>
            </div>
            <div>
              <dt>Synthetic clinics</dt>
              <dd>{summary.sampleClinicCount}</dd>
            </div>
          </dl>
        </section>
      ) : (
        <section className="alert alert-danger" role="status">
          <p>Clinic data is unavailable. Check API readiness and refresh.</p>
        </section>
      )}

      {summary && (
        <WorkspaceClient
          initialSession={initialAuth.session}
          initialSessionExpired={initialAuth.expired}
          initialPublicClinics={publicClinics}
        />
      )}
    </main>
  );
}
