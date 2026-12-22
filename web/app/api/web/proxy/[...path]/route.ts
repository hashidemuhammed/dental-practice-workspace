import { NextRequest, NextResponse } from "next/server";
import {
  buildSessionCookieOptions,
  getApiOrigin,
  hasDisallowedGeoQueryParam,
  hasValidCsrfHeader,
  isPublicProxyRequest,
  isProtectedDocumentDownload,
  isProtectedDocumentProxyPath,
  resolveSafeBackendPath,
  SESSION_COOKIE_NAME
} from "../../../../../lib/api-config";

type RouteContext = {
  params: Promise<{ path: string[] }>;
};

const STATE_CHANGING_METHODS = new Set(["POST", "PUT", "PATCH", "DELETE"]);
const SAFE_ERROR_CODES = new Set([
  "approved_prescription_requires_amend",
  "approved_snapshot_integrity_unavailable",
  "authorization_revoked",
  "conflict",
  "csrf_validation_failed",
  "document_integrity_unavailable",
  "document_job_unavailable",
  "document_superseded",
  "document_unavailable",
  "forbidden",
  "geolocation_query_disallowed",
  "idempotency_payload_mismatch",
  "invalid_credentials",
  "invalid_purpose",
  "invalid_request",
  "invalid_route",
  "missing_idempotency_key",
  "not_found",
  "pdf_render_failed",
  "prescription_not_in_review",
  "reviewed_hash_stale",
  "service_unavailable",
  "too_many_requests",
  "unauthorized",
  "unsupported_locale",
  "validation_flags",
  "version_conflict"
]);

type JsonObject = Record<string, unknown>;

const UUID_VALUE_PATTERN = /^[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}$/;

function asObject(value: unknown): JsonObject | null {
  return typeof value === "object" && value !== null && !Array.isArray(value)
    ? value as JsonObject
    : null;
}

function statusErrorCode(status: number): string {
  if (status === 401) return "unauthorized";
  if (status === 403) return "forbidden";
  if (status === 404) return "not_found";
  if (status === 429) return "too_many_requests";
  if (status >= 500) return "service_unavailable";
  return "request_failed";
}

async function safeUpstreamError(upstream: Response): Promise<string> {
  if (upstream.headers.get("content-type")?.toLowerCase().includes("application/json")) {
    const body: unknown = await upstream.json().catch(() => null);
    const error = asObject(body)?.error;
    if (typeof error === "string" && SAFE_ERROR_CODES.has(error)) return error;
  }
  return statusErrorCode(upstream.status);
}

function genericErrorResponse(status: number, error: string): NextResponse {
  return NextResponse.json(
    { error },
    { status, headers: { "Cache-Control": "no-store" } }
  );
}

function safeStatusPayload(value: unknown): JsonObject | null {
  const source = asObject(value);
  if (!source) return null;
  const validStatuses = new Set(["Queued", "Processing", "Ready", "Failed", "Superseded"]);
  const validLocales = new Set(["en", "en-ml"]);
  if (
    typeof source.id !== "string" ||
    !UUID_VALUE_PATTERN.test(source.id) ||
    typeof source.status !== "string" ||
    !validStatuses.has(source.status) ||
    typeof source.locale !== "string" ||
    !validLocales.has(source.locale) ||
    typeof source.templateVersion !== "string"
  ) {
    return null;
  }
  const digest = typeof source.digest === "string" && /^[0-9a-fA-F]{64}$/.test(source.digest)
    ? source.digest
    : null;
  const errorCode = typeof source.errorCode === "string" && SAFE_ERROR_CODES.has(source.errorCode)
    ? source.errorCode
    : null;
  return {
    id: source.id,
    status: source.status,
    locale: source.locale,
    templateVersion: source.templateVersion,
    digest,
    attemptCount: typeof source.attemptCount === "number" && Number.isSafeInteger(source.attemptCount)
      ? source.attemptCount
      : 0,
    errorCode
  };
}

function safePatientDocuments(value: unknown): JsonObject[] | null {
  if (!Array.isArray(value)) return null;
  return value.flatMap((item) => {
    const source = asObject(item);
    if (
      !source ||
      typeof source.id !== "string" ||
      !UUID_VALUE_PATTERN.test(source.id) ||
      source.status !== "Ready" ||
      (source.locale !== "en" && source.locale !== "en-ml") ||
      typeof source.templateVersion !== "string"
    ) return [];
    return [{
      id: source.id,
      status: "Ready",
      locale: source.locale,
      templateVersion: source.templateVersion,
      createdAtUtc: typeof source.createdAtUtc === "string" ? source.createdAtUtc : "",
      readyAtUtc: typeof source.readyAtUtc === "string" ? source.readyAtUtc : null
    }];
  });
}

function safePdfHeaders(upstream: Response, byteLength: number): Headers {
  const headers = new Headers({
    "Content-Type": "application/pdf",
    "Content-Length": String(byteLength),
    "Content-Disposition": "attachment; filename=\"document.pdf\"",
    "Cache-Control": "no-store",
    "X-Content-Type-Options": "nosniff"
  });
  const contentSecurityPolicy = upstream.headers.get("content-security-policy");
  if (contentSecurityPolicy && contentSecurityPolicy.length <= 512 && !/[\r\n]/.test(contentSecurityPolicy)) {
    headers.set("Content-Security-Policy", contentSecurityPolicy);
  }
  return headers;
}

function clearExpiredSessionCookie(response: NextResponse, request: NextRequest, isPublic: boolean): void {
  if (!isPublic && response.status === 401) {
    response.cookies.set({
      ...buildSessionCookieOptions(request, 0),
      value: ""
    });
  }
}

async function handleProxy(request: NextRequest, context: RouteContext) {
  if (STATE_CHANGING_METHODS.has(request.method) && !hasValidCsrfHeader(request)) {
    return NextResponse.json({ error: "csrf_validation_failed" }, { status: 403 });
  }

  if (hasDisallowedGeoQueryParam(request.nextUrl.searchParams)) {
    return NextResponse.json({ error: "geolocation_query_disallowed" }, { status: 400 });
  }

  const { path } = await context.params;
  const backendPath = resolveSafeBackendPath(path, request.method);
  if (!backendPath) {
    return NextResponse.json({ error: "invalid_route" }, { status: 400 });
  }

  const isPublic = isPublicProxyRequest(request.method, path);
  const token = request.cookies.get(SESSION_COOKIE_NAME)?.value;
  if (!isPublic && !token) {
    return NextResponse.json({ error: "unauthorized" }, { status: 401 });
  }

  const targetUrl = new URL(backendPath, getApiOrigin());
  request.nextUrl.searchParams.forEach((value, key) => {
    targetUrl.searchParams.append(key, value);
  });

  const headers = new Headers();
  if (token) {
    headers.set("Authorization", `Bearer ${token}`);
  }

  const contentType = request.headers.get("content-type");
  if (contentType) {
    headers.set("Content-Type", contentType);
  }

  const idempotencyKey = request.headers.get("idempotency-key");
  if (idempotencyKey) {
    headers.set("Idempotency-Key", idempotencyKey);
  }

  const accessPurpose = request.headers.get("x-access-purpose");
  if (accessPurpose) {
    headers.set("X-Access-Purpose", accessPurpose);
  }

  const bodyText = STATE_CHANGING_METHODS.has(request.method) ? await request.text() : undefined;

  try {
    const upstream = await fetch(targetUrl, {
      method: request.method,
      headers,
      body: bodyText && bodyText.length > 0 ? bodyText : undefined,
      cache: "no-store",
      signal: AbortSignal.timeout(8000)
    });

    const isProtectedDocuments = isProtectedDocumentProxyPath(path);
    const isDownload = isProtectedDocumentDownload(path);
    const isPdf = upstream.headers.get("content-type")?.split(";")[0]?.trim().toLowerCase() === "application/pdf";

    if (isDownload || isPdf) {
      if (!upstream.ok) {
        const response = genericErrorResponse(upstream.status, statusErrorCode(upstream.status));
        clearExpiredSessionCookie(response, request, isPublic);
        return response;
      }
      if (!isPdf) {
        const response = genericErrorResponse(502, "invalid_document_response");
        clearExpiredSessionCookie(response, request, isPublic);
        return response;
      }
      const bytes = await upstream.arrayBuffer();
      return new NextResponse(bytes, {
        status: upstream.status,
        headers: safePdfHeaders(upstream, bytes.byteLength)
      });
    }

    if (!upstream.ok) {
      const response = genericErrorResponse(upstream.status, await safeUpstreamError(upstream));
      clearExpiredSessionCookie(response, request, isPublic);
      return response;
    }

    if (isProtectedDocuments) {
      const payload: unknown = await upstream.json().catch(() => null);
      const safePayload = path[0] === "patient"
        ? safePatientDocuments(payload)
        : safeStatusPayload(payload);
      if (safePayload === null) {
        return genericErrorResponse(502, "invalid_document_response");
      }
      return NextResponse.json(safePayload, {
        status: upstream.status,
        headers: { "Cache-Control": "no-store" }
      });
    }

    const text = await upstream.text();
    const response = new NextResponse(text, {
      status: upstream.status,
      headers: {
        "Content-Type": upstream.headers.get("content-type") ?? "application/json",
        "Cache-Control": "no-store"
      }
    });

    clearExpiredSessionCookie(response, request, isPublic);

    return response;
  } catch {
    return NextResponse.json({ error: "service_unavailable" }, { status: 503 });
  }
}

export const GET = handleProxy;
export const POST = handleProxy;
export const PUT = handleProxy;
export const PATCH = handleProxy;
export const DELETE = handleProxy;
