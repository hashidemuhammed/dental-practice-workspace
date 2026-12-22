"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import {
  documentStatusLabel,
  documentUnavailableMessage,
  safeDocumentErrorCode,
  type ProtectedDocumentStatus
} from "../../lib/protected-documents";
import { SecurePdfActions } from "./SecurePdfActions";

export type DentistApprovalReference = {
  snapshotId: string;
  prescriptionId: string;
  revisionNumber: number;
  superseded: boolean;
};

type DocumentState = {
  document: ProtectedDocumentStatus | null;
  loading: boolean;
  errorCode: string | null;
  errorMessage: string;
};

type Props = {
  selectedPatientId: string;
  approvals: DentistApprovalReference[];
  onAccessDenied: (status: number, message: string) => void;
};

const LOCALES = [
  { value: "en-ml", label: "Bilingual Malayalam / English" },
  { value: "en", label: "English" }
] as const;

function stateKey(prescriptionId: string, locale: string): string {
  return `${prescriptionId}:${locale}`;
}

function readDocumentStatus(value: unknown): ProtectedDocumentStatus | null {
  if (typeof value !== "object" || value === null) return null;
  const candidate = value as Partial<ProtectedDocumentStatus>;
  if (
    typeof candidate.id !== "string" ||
    !["Queued", "Processing", "Ready", "Failed", "Superseded"].includes(candidate.status ?? "") ||
    !["en", "en-ml"].includes(candidate.locale ?? "") ||
    typeof candidate.templateVersion !== "string"
  ) {
    return null;
  }
  return candidate as ProtectedDocumentStatus;
}

function newIdempotencyKey(): string {
  return typeof crypto !== "undefined" && typeof crypto.randomUUID === "function"
    ? crypto.randomUUID()
    : `p05-${Date.now()}-${Math.random().toString(16).slice(2)}`;
}

function waitForPoll(signal: AbortSignal): Promise<void> {
  return new Promise((resolve, reject) => {
    if (signal.aborted) {
      reject(new DOMException("Aborted", "AbortError"));
      return;
    }
    const onAbort = () => {
      window.clearTimeout(timer);
      reject(new DOMException("Aborted", "AbortError"));
    };
    const timer = window.setTimeout(() => {
      signal.removeEventListener("abort", onAbort);
      resolve();
    }, 1000);
    signal.addEventListener("abort", onAbort, { once: true });
  });
}

export function DentistProtectedDocuments({ selectedPatientId, approvals, onAccessDenied }: Props) {
  const [documents, setDocuments] = useState<Record<string, DocumentState>>({});
  const controllersRef = useRef(new Map<string, AbortController>());

  const updateState = useCallback((key: string, patch: Partial<DocumentState>) => {
    setDocuments(current => {
      const previous = current[key] ?? {
        document: null,
        loading: false,
        errorCode: null,
        errorMessage: ""
      };
      return { ...current, [key]: { ...previous, ...patch } };
    });
  }, []);

  const requestStatus = useCallback(async (
    key: string,
    documentId: string,
    signal: AbortSignal
  ): Promise<ProtectedDocumentStatus | null> => {
    const response = await fetch(`/api/web/proxy/documents/${documentId}/status`, {
      cache: "no-store",
      signal
    });
    if (!response.ok) {
      const code = await safeDocumentErrorCode(response);
      const message = documentUnavailableMessage(response.status);
      updateState(key, { loading: false, errorCode: code, errorMessage: message });
      if (response.status === 401 || response.status === 403) onAccessDenied(response.status, message);
      return null;
    }
    const document = readDocumentStatus(await response.json().catch(() => null));
    if (!document) {
      updateState(key, {
        loading: false,
        errorCode: "error_code_unavailable",
        errorMessage: "Document status is unavailable."
      });
      return null;
    }
    updateState(key, { document, loading: false, errorCode: null, errorMessage: "" });
    return document;
  }, [onAccessDenied, updateState]);

  const requestRender = useCallback(async (
    approval: DentistApprovalReference,
    locale: "en" | "en-ml"
  ) => {
    const key = stateKey(approval.prescriptionId, locale);
    controllersRef.current.get(key)?.abort();
    const controller = new AbortController();
    controllersRef.current.set(key, controller);
    updateState(key, { loading: true, errorCode: null, errorMessage: "" });
    try {
      const response = await fetch(`/api/web/proxy/approved-prescriptions/${approval.prescriptionId}/render`, {
        method: "POST",
        cache: "no-store",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE,
          "Idempotency-Key": newIdempotencyKey()
        },
        body: JSON.stringify({ locale }),
        signal: controller.signal
      });
      if (!response.ok) {
        const code = await safeDocumentErrorCode(response);
        const message = documentUnavailableMessage(response.status);
        updateState(key, { loading: false, errorCode: code, errorMessage: message });
        if (response.status === 401 || response.status === 403) onAccessDenied(response.status, message);
        return;
      }

      const document = readDocumentStatus(await response.json().catch(() => null));
      if (!document) {
        updateState(key, {
          loading: false,
          errorCode: "error_code_unavailable",
          errorMessage: "Document status is unavailable."
        });
        return;
      }
      updateState(key, { document, loading: false, errorCode: null, errorMessage: "" });

      let current = document;
      for (let attempt = 0; attempt < 30 && ["Queued", "Processing"].includes(current.status); attempt++) {
        await waitForPoll(controller.signal);
        const next = await requestStatus(key, document.id, controller.signal);
        if (!next) return;
        current = next;
      }
    } catch {
      if (!controller.signal.aborted) {
        updateState(key, {
          loading: false,
          errorCode: "service_unavailable",
          errorMessage: documentUnavailableMessage(503)
        });
      }
    } finally {
      if (controllersRef.current.get(key) === controller) controllersRef.current.delete(key);
    }
  }, [onAccessDenied, requestStatus, updateState]);

  useEffect(() => {
    setDocuments({});
    for (const approval of approvals) {
      if (!approval.superseded) void requestRender(approval, "en-ml");
    }
    return () => {
      for (const controller of controllersRef.current.values()) controller.abort();
      controllersRef.current.clear();
    };
  }, [approvals, requestRender, selectedPatientId]);

  async function checkStatus(approval: DentistApprovalReference, locale: "en" | "en-ml", documentId: string) {
    const key = stateKey(approval.prescriptionId, locale);
    controllersRef.current.get(key)?.abort();
    const controller = new AbortController();
    controllersRef.current.set(key, controller);
    updateState(key, { loading: true, errorCode: null, errorMessage: "" });
    try {
      await requestStatus(key, documentId, controller.signal);
    } catch {
      if (!controller.signal.aborted) {
        updateState(key, {
          loading: false,
          errorCode: "service_unavailable",
          errorMessage: documentUnavailableMessage(503)
        });
      }
    } finally {
      if (controllersRef.current.get(key) === controller) controllersRef.current.delete(key);
    }
  }

  return (
    <section aria-labelledby="protected-document-heading">
      <h3 id="protected-document-heading">Protected document status</h3>
      <p className="alert alert-info synthetic-document-notice">
        Synthetic academic output only. PDFs reproduce approved snapshots and are not for clinical use; no new clinical advice is generated.
      </p>
      {approvals.map(approval => (
        <article className="subpanel stack-tight document-approval-card" key={approval.snapshotId}>
          <h4>
            Approval {approval.snapshotId.slice(0, 8)} · Revision {approval.revisionNumber}
            {approval.superseded && <span className="badge badge-danger document-superseded">Superseded</span>}
          </h4>
          <div className="document-locale-grid">
            {LOCALES.map(({ value: locale, label }) => {
              const key = stateKey(approval.prescriptionId, locale);
              const state = documents[key] ?? {
                document: null,
                loading: false,
                errorCode: null,
                errorMessage: ""
              };
              const document = state.document;
              return (
                <div className="document-locale-card" key={locale}>
                  <div className="section-head document-card-head">
                    <h4>{label}</h4>
                    {document && (
                      <span className={`badge ${document.status === "Ready" ? "badge-success" : document.status === "Failed" || document.status === "Superseded" ? "badge-danger" : "badge-neutral"}`}>
                        {documentStatusLabel(document.status)}
                      </span>
                    )}
                    {!document && state.loading && <span className="badge badge-neutral">Queued</span>}
                  </div>
                  {document && (
                    <dl className="document-metadata">
                      <div><dt>Template</dt><dd><code>{document.templateVersion}</code></dd></div>
                      <div><dt>SHA-256 prefix</dt><dd><code>{document.digest?.slice(0, 12) ?? "Pending"}</code></dd></div>
                    </dl>
                  )}
                  {document?.status === "Superseded" && <span className="badge badge-danger">Superseded</span>}
                  {document?.status === "Failed" && (
                    <p className="alert alert-danger" role="alert">
                      Render failed{document.errorCode ? <> · <code>{document.errorCode}</code></> : ""}. Retry is available.
                    </p>
                  )}
                  {state.errorMessage && (
                    <p className="alert alert-danger" role="alert">
                      {state.errorMessage}
                      {state.errorCode && <span> Error code: <code>{state.errorCode}</code></span>}
                    </p>
                  )}
                  <div className="actions-row document-actions">
                    {!approval.superseded && !document && locale === "en" && !state.loading && (
                      <button type="button" className="btn btn-small" onClick={() => void requestRender(approval, locale)}>
                        Request English PDF
                      </button>
                    )}
                    {!approval.superseded && document?.status === "Failed" && (
                      <button type="button" className="btn btn-small btn-primary" disabled={state.loading} onClick={() => void requestRender(approval, locale)}>
                        Retry Render
                      </button>
                    )}
                    {!approval.superseded && document && (
                      <button type="button" className="btn btn-small" disabled={state.loading} onClick={() => void checkStatus(approval, locale, document.id)}>
                        {state.loading ? "Checking..." : "Check status"}
                      </button>
                    )}
                    {document?.status === "Ready" && (
                      <SecurePdfActions
                        key={`${selectedPatientId}:${document.id}`}
                        documentId={document.id}
                        downloadPath={`/api/web/proxy/documents/${document.id}/download`}
                        onAccessDenied={onAccessDenied}
                      />
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        </article>
      ))}
      {approvals.length === 0 && <p className="muted">No approved document snapshots for this encounter.</p>}
    </section>
  );
}
