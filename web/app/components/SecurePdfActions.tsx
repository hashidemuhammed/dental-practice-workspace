"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { documentUnavailableMessage } from "../../lib/protected-documents";

type Props = {
  documentId: string;
  downloadPath: string;
  onAccessDenied?: (status: number, message: string) => void;
};

export function SecurePdfActions({ documentId, downloadPath, onAccessDenied }: Props) {
  const [previewUrl, setPreviewUrl] = useState<string | null>(null);
  const [working, setWorking] = useState<"preview" | "download" | null>(null);
  const [error, setError] = useState("");
  const previewUrlRef = useRef<string | null>(null);
  const requestRef = useRef<AbortController | null>(null);
  const temporaryUrlsRef = useRef(new Set<string>());

  const revokePreview = useCallback(() => {
    if (previewUrlRef.current) {
      URL.revokeObjectURL(previewUrlRef.current);
      previewUrlRef.current = null;
    }
    setPreviewUrl(null);
  }, []);

  useEffect(() => {
    setError("");
    setWorking(null);
    return () => {
      requestRef.current?.abort();
      if (previewUrlRef.current) URL.revokeObjectURL(previewUrlRef.current);
      for (const url of temporaryUrlsRef.current) URL.revokeObjectURL(url);
      temporaryUrlsRef.current.clear();
    };
  }, [documentId]);

  async function fetchPdf(controller: AbortController): Promise<Blob | null> {
    const response = await fetch(downloadPath, {
      cache: "no-store",
      headers: { Accept: "application/pdf" },
      signal: controller.signal
    });
    if (!response.ok) {
      const message = documentUnavailableMessage(response.status);
      setError(message);
      if (response.status === 401 || response.status === 403) {
        onAccessDenied?.(response.status, message);
      }
      return null;
    }
    if (response.headers.get("content-type")?.split(";")[0]?.trim().toLowerCase() !== "application/pdf") {
      setError("The document response was not a PDF.");
      return null;
    }
    const blob = await response.blob();
    const signature = new TextDecoder().decode(await blob.slice(0, 5).arrayBuffer());
    if (signature !== "%PDF-") {
      setError("The document response could not be verified as a PDF.");
      return null;
    }
    return blob;
  }

  async function openPreview() {
    requestRef.current?.abort();
    const controller = new AbortController();
    requestRef.current = controller;
    setWorking("preview");
    setError("");
    try {
      const blob = await fetchPdf(controller);
      if (!blob || controller.signal.aborted) return;
      revokePreview();
      const url = URL.createObjectURL(blob);
      previewUrlRef.current = url;
      setPreviewUrl(url);
    } catch {
      if (!controller.signal.aborted) setError(documentUnavailableMessage(503));
    } finally {
      if (requestRef.current === controller) requestRef.current = null;
      if (!controller.signal.aborted) setWorking(null);
    }
  }

  async function downloadPdf() {
    requestRef.current?.abort();
    const controller = new AbortController();
    requestRef.current = controller;
    setWorking("download");
    setError("");
    try {
      const blob = await fetchPdf(controller);
      if (!blob || controller.signal.aborted) return;
      const url = URL.createObjectURL(blob);
      temporaryUrlsRef.current.add(url);
      const link = document.createElement("a");
      link.href = url;
      link.download = `approved-document-${documentId.slice(0, 8)}.pdf`;
      document.body.appendChild(link);
      link.click();
      link.remove();
      window.setTimeout(() => {
        URL.revokeObjectURL(url);
        temporaryUrlsRef.current.delete(url);
      }, 1000);
    } catch {
      if (!controller.signal.aborted) setError(documentUnavailableMessage(503));
    } finally {
      if (requestRef.current === controller) requestRef.current = null;
      if (!controller.signal.aborted) setWorking(null);
    }
  }

  return (
    <>
      <div className="actions-row document-actions">
        <button type="button" className="btn btn-small" disabled={working !== null} onClick={() => void openPreview()}>
          {working === "preview" ? "Loading preview..." : "Preview"}
        </button>
        <button type="button" className="btn btn-small" disabled={working !== null} onClick={() => void downloadPdf()}>
          {working === "download" ? "Preparing download..." : "Download PDF"}
        </button>
      </div>
      {error && <p className="alert alert-danger" role="alert">{error}</p>}
      {previewUrl && (
        <div className="pdf-preview-backdrop" onClick={revokePreview}>
          <section
            className="pdf-preview-dialog"
            role="dialog"
            aria-modal="true"
            aria-label="Protected PDF preview"
            tabIndex={-1}
            onClick={event => event.stopPropagation()}
            onKeyDown={event => {
              if (event.key === "Escape") revokePreview();
            }}
          >
            <div className="section-head">
              <h3>Protected PDF preview</h3>
              <button type="button" className="btn btn-small" onClick={revokePreview}>Close preview</button>
            </div>
            <iframe
              className="pdf-preview-frame"
              title="Synthetic approved document PDF"
              src={previewUrl}
              sandbox="allow-same-origin"
            />
          </section>
        </div>
      )}
    </>
  );
}
