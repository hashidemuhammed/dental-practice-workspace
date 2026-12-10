"use client";

import { useCallback, useEffect, useState } from "react";
import type { AuditEventItem, AuditPage } from "../../lib/types";

type AuditLogPanelProps = {
  clinicId: number | null;
  isPlatformReviewer: boolean;
  refreshSignal: number;
  onAccessDenied: (status: number, message: string) => void;
};

export function AuditLogPanel({
  clinicId,
  isPlatformReviewer,
  refreshSignal,
  onAccessDenied
}: AuditLogPanelProps) {
  const [items, setItems] = useState<AuditEventItem[]>([]);
  const [nextCursor, setNextCursor] = useState<number | null>(null);
  const [hasMore, setHasMore] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const loadPage = useCallback(
    async (cursor: number | null, append: boolean) => {
      setLoading(true);
      setError(null);

      try {
        const params = new URLSearchParams({ limit: "15" });
        if (!isPlatformReviewer && clinicId !== null) {
          params.set("clinicId", String(clinicId));
        } else if (isPlatformReviewer && clinicId !== null) {
          params.set("clinicId", String(clinicId));
        }
        if (cursor !== null) {
          params.set("cursor", String(cursor));
        }

        const response = await fetch(`/api/web/proxy/audit?${params.toString()}`, {
          cache: "no-store"
        });

        if (response.status === 401 || response.status === 403) {
          onAccessDenied(response.status, "Audit log access denied for the current scope.");
          return;
        }

        if (!response.ok) {
          setError("Could not load audit events.");
          return;
        }

        const page: AuditPage = await response.json();
        setItems((prev) => (append ? [...prev, ...page.items] : page.items));
        setNextCursor(page.nextCursor);
        setHasMore(page.hasMore);
      } catch {
        setError("Service unavailable while loading audit events.");
      } finally {
        setLoading(false);
      }
    },
    [clinicId, isPlatformReviewer, onAccessDenied]
  );

  useEffect(() => {
    void loadPage(null, false);
  }, [loadPage, refreshSignal]);

  return (
    <section aria-labelledby="audit-log-heading">
      <div className="section-head">
        <div>
          <h2 id="audit-log-heading">Redacted audit log</h2>
          <p className="muted">
            {isPlatformReviewer && clinicId === null
              ? "PlatformReviewer scope across all redacted events."
              : `Scoped strictly to clinic #${clinicId}. Passwords, tokens, and clinical content are never stored.`}
          </p>
        </div>
        <button type="button" className="btn btn-small" onClick={() => void loadPage(null, false)} disabled={loading}>
          {loading ? "Loading..." : "Refresh audit"}
        </button>
      </div>

      {error && <p className="alert alert-danger" role="alert">{error}</p>}

      {items.length === 0 && !loading ? (
        <p className="muted">No audit events recorded for this scope yet.</p>
      ) : (
        <div className="table-scroll">
          <table>
            <thead>
              <tr>
                <th>Time (UTC)</th>
                <th>Clinic</th>
                <th>Action</th>
                <th>Resource</th>
                <th>Outcome</th>
                <th>Reason</th>
                <th>Correlation</th>
              </tr>
            </thead>
            <tbody>
              {items.map((item) => (
                <tr key={item.id}>
                  <td><code>{new Date(item.occurredAtUtc).toISOString()}</code></td>
                  <td>{item.clinicId ?? "Global"}</td>
                  <td><code>{item.action}</code></td>
                  <td>{item.resourceType}: {item.resourceId}</td>
                  <td>
                    <span
                      className={`badge ${
                        item.outcome === "Success"
                          ? "badge-success"
                          : item.outcome === "Denied"
                            ? "badge-danger"
                            : "badge-neutral"
                      }`}
                    >
                      {item.outcome}
                    </span>
                  </td>
                  <td>{item.reason}</td>
                  <td><code>{item.correlationId}</code></td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {hasMore && nextCursor !== null && (
        <div className="actions-row">
          <button
            type="button"
            className="btn btn-secondary"
            disabled={loading}
            onClick={() => void loadPage(nextCursor, true)}
          >
            {loading ? "Loading..." : "Load older events"}
          </button>
        </div>
      )}
    </section>
  );
}
