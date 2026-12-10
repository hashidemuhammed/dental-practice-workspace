export const dynamic = "force-dynamic";

type Summary = { status: "ready"; mode: string; schemaVersion: number; sampleClinicCount: number };

async function loadSummary(): Promise<Summary | null> {
  try {
    const origin = process.env.DENTAL_API_ORIGIN ?? "http://127.0.0.1:8000";
    const response = await fetch(new URL("/api/v1/foundation/summary", origin), {
      cache: "no-store", signal: AbortSignal.timeout(4500)
    });
    if (!response.ok) return null;
    const data: Summary = await response.json();
    return data.status === "ready" && Number.isInteger(data.sampleClinicCount) ? data : null;
  } catch {
    return null;
  }
}

export default async function Page() {
  const summary = await loadSummary();
  return <main>
    <h1>Practice workspace</h1>
    {summary ? <section>
      <h2>Runtime status</h2>
      <dl>
        <dt>Database schema</dt><dd>{summary.schemaVersion}</dd>
        <dt>Synthetic clinics</dt><dd>{summary.sampleClinicCount}</dd>
      </dl>
    </section> : <p role="status">Clinic data is unavailable. Check API readiness and refresh.</p>}
  </main>;
}
