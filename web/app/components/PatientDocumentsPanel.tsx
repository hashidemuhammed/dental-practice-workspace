"use client";

import { useEffect, useRef, useState } from "react";
import {
  documentStatusLabel,
  documentUnavailableMessage,
  safeDocumentErrorCode,
  type PatientDocument,
  type ProtectedDocumentStatus
} from "../../lib/protected-documents";
import { SecurePdfActions } from "./SecurePdfActions";

type Props = {
  patientIdentityId: string;
  onAccessDenied: (status: number, message: string) => void;
};

type DocumentStatusState = {
  status: ProtectedDocumentStatus["status"];
  templateVersion: string;
  digest: string | null;
  errorMessage: string;
  errorCode: string | null;
  loading: boolean;
};

function readStatus(value: unknown): ProtectedDocumentStatus | null {
  if (typeof value !== "object" || value === null) return null;
  const candidate = value as Partial<ProtectedDocumentStatus>;
  if (
    !["Queued", "Processing", "Ready", "Failed", "Superseded"].includes(candidate.status ?? "") ||
    !["en", "en-ml"].includes(candidate.locale ?? "") ||
    typeof candidate.templateVersion !== "string"
  ) {
    return null;
  }
  return candidate as ProtectedDocumentStatus;
}

function localeLabel(locale: PatientDocument["locale"]): string {
  return locale === "en-ml" ? "Bilingual Malayalam / English" : "English";
}

export function PatientDocumentsPanel({ patientIdentityId, onAccessDenied }: Props) {
  const [documents, setDocuments] = useState<PatientDocument[]>([]);
  const [states, setStates] = useState<Record<string, DocumentStatusState>>({});
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState("");
  const controllersRef = useRef(new Map<string, AbortController>());

  useEffect(() => {
    const controller = new AbortController();
    setDocuments([]);
    setStates({});
    setError("");
    setLoading(true);
    void (async () => {
      try {
        const response = await fetch("/api/web/proxy/patient/documents", {
          cache: "no-store",
          signal: controller.signal
        });
        if (!response.ok) {
          const message = documentUnavailableMessage(response.status);
          setError(message);
          if (response.status === 401 || response.status === 403) onAccessDenied(response.status, message);
          return;
        }
        const value: unknown = await response.json();
        if (!Array.isArray(value)) {
          setError("The document list is temporarily unavailable.");
          return;
        }
        const ready = value.filter((item): item is PatientDocument =>
          typeof item === "object" &&
          item !== null &&
          (item as PatientDocument).status === "Ready" &&
          typeof (item as PatientDocument).id === "string" &&
          ((item as PatientDocument).locale === "en" || (item as PatientDocument).locale === "en-ml")
        );
        setDocuments(ready);
      } catch {
        if (!controller.signal.aborted) setError(documentUnavailableMessage(503));
      } finally {
        if (!controller.signal.aborted) setLoading(false);
      }
    })();
    return () => {
      controller.abort();
      for (const request of controllersRef.current.values()) request.abort();
      controllersRef.current.clear();
    };
  }, [onAccessDenied, patientIdentityId]);

  async function checkStatus(document: PatientDocument) {
    controllersRef.current.get(document.id)?.abort();
    const controller = new AbortController();
    controllersRef.current.set(document.id, controller);
    setStates(current => ({
      ...current,
      [document.id]: {
        status: "Queued",
        templateVersion: document.templateVersion,
        digest: null,
        errorMessage: "",
        errorCode: null,
        loading: true
      }
    }));
    try {
      const response = await fetch(`/api/web/proxy/documents/${document.id}/status`, {
        cache: "no-store",
        signal: controller.signal
      });
      if (!response.ok) {
        const code = await safeDocumentErrorCode(response);
        const message = documentUnavailableMessage(response.status);
        setStates(current => ({
          ...current,
          [document.id]: {
            status: "Failed",
            templateVersion: document.templateVersion,
            digest: null,
            errorMessage: message,
            errorCode: code,
            loading: false
          }
        }));
        if (response.status === 401 || response.status === 403) onAccessDenied(response.status, message);
        return;
      }
      const status = readStatus(await response.json().catch(() => null));
      if (!status) {
        setStates(current => ({
          ...current,
          [document.id]: {
            status: "Failed",
            templateVersion: document.templateVersion,
            digest: null,
            errorMessage: "Document status is temporarily unavailable.",
            errorCode: "error_code_unavailable",
            loading: false
          }
        }));
        return;
      }
      setStates(current => ({
        ...current,
        [document.id]: {
          status: status.status,
          templateVersion: status.templateVersion,
          digest: status.digest,
          errorMessage: "",
          errorCode: status.errorCode,
          loading: false
        }
      }));
    } catch {
      if (!controller.signal.aborted) {
        setStates(current => ({
          ...current,
          [document.id]: {
            status: "Failed",
            templateVersion: document.templateVersion,
            digest: null,
            errorMessage: documentUnavailableMessage(503),
            errorCode: "service_unavailable",
            loading: false
          }
        }));
      }
    } finally {
      if (controllersRef.current.get(document.id) === controller) controllersRef.current.delete(document.id);
    }
  }

  return (
    <section aria-labelledby="patient-documents-heading">
      <div className="section-head">
        <div>
          <h2 id="patient-documents-heading">Documents</h2>
          <p className="muted">Only approved, Ready documents in your patient scope are listed.</p>
        </div>
        <span className="badge badge-accent">Synthetic academic output only</span>
      </div>
      <p className="alert alert-info synthetic-document-notice">
        Documents reproduce an approved snapshot and are not for clinical use. This portal does not create advice or offer external sharing.
      </p>
      {loading && <p className="muted" role="status">Loading approved documents...</p>}
      {error && <p className="alert alert-danger" role="alert">{error}</p>}
      {!loading && !error && documents.length === 0 && (
        <p className="alert alert-info" role="status">No approved documents are currently available.</p>
      )}
      <div className="document-list">
        {documents.map(document => {
          const state = states[document.id];
          const currentStatus: ProtectedDocumentStatus["status"] = state?.status ?? "Ready";
          const templateVersion = state?.templateVersion ?? document.templateVersion;
          const documentError = state?.errorMessage ?? "";
          return (
            <article className="subpanel stack-tight patient-document-card" key={document.id}>
              <div className="section-head document-card-head">
                <div>
                  <h3>{localeLabel(document.locale)}</h3>
                  <p className="muted">Document reference <code>{document.id.slice(0, 12)}</code></p>
                </div>
                <div className="badges-row">
                  <span className={`badge ${currentStatus === "Ready" ? "badge-success" : currentStatus === "Superseded" || currentStatus === "Failed" ? "badge-danger" : "badge-neutral"}`}>
                    {state ? documentStatusLabel(currentStatus) : "Ready"}
                  </span>
                  {currentStatus === "Superseded" && <span className="badge badge-danger">Superseded</span>}
                </div>
              </div>
              <dl className="document-metadata">
                <div><dt>Locale</dt><dd>{document.locale}</dd></div>
                <div><dt>Template</dt><dd><code>{templateVersion}</code></dd></div>
                <div>
                  <dt>Document created</dt>
                  <dd>{document.createdAtUtc ? new Date(document.createdAtUtc).toLocaleString() : "Date unavailable"}</dd>
                </div>
                {state?.digest && <div><dt>SHA-256 prefix</dt><dd><code>{state.digest.slice(0, 12)}</code></dd></div>}
              </dl>
              {documentError && (
                <p className="alert alert-danger" role="alert">
                  {documentError}
                  {state?.errorCode && <span> Error code: <code>{state.errorCode}</code></span>}
                </p>
              )}
              <div className="actions-row document-actions">
                <button
                  type="button"
                  className="btn btn-small"
                  disabled={state?.loading ?? false}
                  onClick={() => void checkStatus(document)}
                >
                  {state?.loading ? "Checking..." : "Check status"}
                </button>
                {currentStatus === "Ready" && (
                  <SecurePdfActions
                    key={`${patientIdentityId}:${document.id}`}
                    documentId={document.id}
                    downloadPath={`/api/web/proxy/documents/${document.id}/download`}
                    onAccessDenied={onAccessDenied}
                  />
                )}
              </div>
            </article>
          );
        })}
      </div>
    </section>
  );
}
