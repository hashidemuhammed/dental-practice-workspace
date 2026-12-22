export type ProtectedDocumentStatus = {
  id: string;
  status: "Queued" | "Processing" | "Ready" | "Failed" | "Superseded";
  locale: "en" | "en-ml";
  templateVersion: string;
  digest: string | null;
  attemptCount: number;
  errorCode: string | null;
};

export type PatientDocument = {
  id: string;
  status: string;
  locale: "en" | "en-ml";
  templateVersion: string;
  createdAtUtc: string;
  readyAtUtc: string | null;
};

const SAFE_DOCUMENT_ERROR_CODES = new Set([
  "approved_snapshot_integrity_unavailable",
  "document_integrity_unavailable",
  "document_job_unavailable",
  "document_superseded",
  "document_unavailable",
  "forbidden",
  "not_found",
  "pdf_render_failed",
  "service_unavailable",
  "unsupported_locale",
  "unauthorized"
]);

export async function safeDocumentErrorCode(response: Response): Promise<string> {
  const body: unknown = await response.json().catch(() => null);
  if (typeof body !== "object" || body === null || !("error" in body)) {
    return "error_code_unavailable";
  }
  const code = (body as { error?: unknown }).error;
  return typeof code === "string" && SAFE_DOCUMENT_ERROR_CODES.has(code)
    ? code
    : "error_code_unavailable";
}

export function documentUnavailableMessage(status: number): string {
  if (status === 401) return "Your session expired. Sign in again to continue.";
  if (status === 403 || status === 404) {
    return "This document is unavailable, expired, or access was revoked.";
  }
  return "The document service is temporarily unavailable. Try again later.";
}

export function documentStatusLabel(status: ProtectedDocumentStatus["status"]): string {
  if (status === "Processing") return "Running";
  return status;
}
