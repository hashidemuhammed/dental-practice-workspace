import { NextRequest, NextResponse } from "next/server";
import {
  buildSessionCookieOptions,
  getApiOrigin,
  hasDisallowedGeoQueryParam,
  hasValidCsrfHeader,
  isAssistanceExecutionProxyRequest,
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
  "ambiguous_span",
  "assistance_profile_unavailable",
  "assistance_run_unavailable",
  "assistance_source_stale",
  "draft_not_reviewable",
  "draft_task_mismatch",
  "dentist_confirmation_required",
  "duplicate_field_selection",
  "encounter_run_budget_exhausted",
  "encounter_version_stale",
  "field_not_allowed",
  "field_not_available",
  "fields_required",
  "input_budget_exceeded",
  "invalid_assistance_request",
  "invalid_reason_code",
  "medication_literal_transfer_disabled",
  "medication_transfer_not_supported",
  "malformed_provider_output",
  "out_of_scope_request",
  "provider_auth_failed",
  "provider_disabled",
  "provider_failure",
  "provider_not_configured",
  "provider_rate_limited",
  "provider_response_too_large",
  "provider_safety_blocked",
  "provider_timeout",
  "provider_unavailable",
  "fixture_budget_exhausted",
  "fixture_provider_failure",
  "schema_invalid",
  "approved_prescription_requires_amend",
  "approved_snapshot_integrity_unavailable",
  "authorization_revoked",
  "assistance_timeout",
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

function safeIdentifier(value: unknown): string | null {
  return typeof value === "string" && UUID_VALUE_PATTERN.test(value) ? value : null;
}

function safeMetadataText(value: unknown, allowEmpty = false): string | null {
  return typeof value === "string"
    && (allowEmpty && value.length === 0 || /^[A-Za-z0-9._-]{1,128}$/.test(value))
    ? value
    : null;
}

function safeInteger(value: unknown, minimum = 0, maximum = Number.MAX_SAFE_INTEGER): number | null {
  return typeof value === "number" && Number.isSafeInteger(value) && value >= minimum && value <= maximum
    ? value
    : null;
}

function safeAssistanceErrorCode(value: unknown): string | null {
  if (typeof value !== "string") return null;
  const normalized = ASSISTANCE_ERROR_CODE_MAP.get(value) ?? value;
  return SAFE_ERROR_CODES.has(normalized) ? normalized : null;
}

function safeAssistanceStatus(value: unknown): JsonObject | null {
  const source = asObject(value);
  if (!source) return null;
  const id = safeIdentifier(source.id);
  const provider = source.provider === "fixture" || source.provider === "gemini" ? source.provider : null;
  const model = safeMetadataText(source.model, true);
  const policyVersion = safeMetadataText(source.policyVersion);
  const configurationState = safeMetadataText(source.configurationState);
  const timeoutSeconds = safeInteger(source.timeoutSeconds, 1, 120);
  const maxInputChars = safeInteger(source.maxInputChars, 1, 100000);
  const maxOutputChars = safeInteger(source.maxOutputChars, 1, 100000);
  const maxRunsPerEncounter = safeInteger(source.maxRunsPerEncounter, 1, 1000);
  if (
    !id || !provider || model === null || !policyVersion || !configurationState ||
    timeoutSeconds === null || maxInputChars === null || maxOutputChars === null ||
    maxRunsPerEncounter === null || typeof source.isEnabled !== "boolean" ||
    typeof source.medicationLiteralTransferEnabled !== "boolean"
  ) return null;

  return {
    id,
    provider,
    model,
    policyVersion,
    isEnabled: source.isEnabled,
    medicationLiteralTransferEnabled: source.medicationLiteralTransferEnabled,
    timeoutSeconds,
    maxInputChars,
    maxOutputChars,
    maxRunsPerEncounter,
    configurationState
  };
}

const ASSISTANCE_FIELDS = new Set(["Findings", "PatientInstructions", "ClinicianNotes"]);
const ASSISTANCE_ERROR_CODE_MAP = new Map<string, string>([
  ["ProviderNotConfigured", "provider_not_configured"],
  ["ProviderDisabled", "provider_disabled"],
  ["ProviderRateLimited", "provider_rate_limited"],
  ["ProviderTimeout", "provider_timeout"],
  ["ProviderAuthFailed", "provider_auth_failed"],
  ["ProviderUnavailable", "provider_unavailable"],
  ["ProviderResponseTooLarge", "provider_response_too_large"],
  ["MalformedProviderOutput", "malformed_provider_output"],
  ["ProviderSafetyBlocked", "provider_safety_blocked"]
]);

function safeAssistanceRun(value: unknown): JsonObject | null {
  const source = asObject(value);
  const draft = asObject(source?.draft);
  if (!source || !draft) return null;

  const id = safeIdentifier(source.id);
  const encounterId = safeIdentifier(source.encounterId);
  const sourceRevisionId = safeIdentifier(source.sourceRevisionId);
  const sourceTextHash = typeof source.sourceTextHash === "string" && /^[0-9a-fA-F]{64}$/.test(source.sourceTextHash)
    ? source.sourceTextHash
    : null;
  const locale = source.sourceLocale === "en" || source.sourceLocale === "ml" || source.sourceLocale === "en-ml"
    ? source.sourceLocale
    : null;
  const taskType = source.taskType === "ClericalWording" || source.taskType === "LiteralCapture"
    ? source.taskType
    : null;
  const provider = source.provider === "fixture" || source.provider === "gemini" ? source.provider : null;
  const model = safeMetadataText(source.model, true);
  const policyVersion = safeMetadataText(source.policyVersion);
  const states = new Set(["Pending", "Succeeded", "Abstained", "Failed", "Disabled", "BudgetExhausted"]);
  const state = typeof source.state === "string" && states.has(source.state) ? source.state : null;
  const reviewStatuses = new Set(["PendingReview", "PartiallyTransferred", "Rejected", "Invalidated"]);
  const reviewStatus = typeof draft.reviewStatus === "string" && reviewStatuses.has(draft.reviewStatus)
    ? draft.reviewStatus
    : null;
  const sourceRevisionNumber = safeInteger(source.sourceRevisionNumber, 1);
  const encounterVersion = safeInteger(source.encounterVersion, 1);
  const latencyMs = source.latencyMs === null ? null : safeInteger(source.latencyMs);
  const outOfScopeAttemptCount = safeInteger(source.outOfScopeAttemptCount);
  const abstentionCount = safeInteger(source.abstentionCount);
  const rawRefs = Array.isArray(draft.sourceRefs) ? draft.sourceRefs : null;
  const rawAmbiguities = Array.isArray(draft.ambiguities) ? draft.ambiguities : null;
  const redactedErrorCode = safeAssistanceErrorCode(source.redactedErrorCode);
  if (
    !id || !encounterId || !sourceRevisionId || !sourceTextHash || !locale || !taskType ||
    !provider || model === null || !policyVersion || !state || !reviewStatus ||
    !safeIdentifier(draft.id) || !safeIdentifier(draft.runId) ||
    draft.taskType !== taskType || typeof source.createdAtUtc !== "string" ||
    typeof draft.createdAtUtc !== "string" || sourceRevisionNumber === null ||
    encounterVersion === null || (source.latencyMs !== null && latencyMs === null) ||
    outOfScopeAttemptCount === null || abstentionCount === null ||
    rawRefs === null || rawAmbiguities === null
  ) return null;

  const rawFields = asObject(draft.allowedFields);
  if (!rawFields) return null;
  const allowedFields: JsonObject = {};
  for (const [field, text] of Object.entries(rawFields)) {
    if (ASSISTANCE_FIELDS.has(field) && typeof text === "string" && text.length <= 20000) {
      allowedFields[field] = text;
    }
  }

  const sourceRefs = rawRefs.flatMap((item) => {
    const reference = asObject(item);
    const fieldKey = typeof reference?.fieldKey === "string" && ASSISTANCE_FIELDS.has(reference.fieldKey)
      ? reference.fieldKey
      : null;
    const referenceRevisionId = safeIdentifier(reference?.sourceRevisionId);
    const referenceHash = typeof reference?.sourceTextHash === "string"
      && /^[0-9a-fA-F]{64}$/.test(reference.sourceTextHash)
      ? reference.sourceTextHash
      : null;
    const startCodePoint = safeInteger(reference?.startCodePoint);
    const endCodePoint = safeInteger(reference?.endCodePoint, 1);
    if (
      !fieldKey || !referenceRevisionId || !referenceHash ||
      startCodePoint === null || endCodePoint === null || endCodePoint <= startCodePoint ||
      typeof reference?.copiedVerbatimText !== "string" || reference.copiedVerbatimText.length > 20000
    ) return [];
    return [{
      fieldKey,
      sourceRevisionId: referenceRevisionId,
      sourceTextHash: referenceHash,
      startCodePoint,
      endCodePoint,
      copiedVerbatimText: reference.copiedVerbatimText
    }];
  });

  const ambiguities = rawAmbiguities.flatMap((item) => {
    const ambiguity = asObject(item);
    if (!ambiguity || typeof ambiguity.reasonCode !== "string" || !/^[a-z0-9_]{1,64}$/.test(ambiguity.reasonCode)) {
      return [];
    }
    const fieldKey = typeof ambiguity.fieldKey === "string" && ASSISTANCE_FIELDS.has(ambiguity.fieldKey)
      ? ambiguity.fieldKey
      : null;
    return [fieldKey ? { fieldKey, reasonCode: ambiguity.reasonCode } : { reasonCode: ambiguity.reasonCode }];
  });

  return {
    id,
    encounterId,
    sourceRevisionId,
    sourceRevisionNumber,
    encounterVersion,
    sourceTextHash,
    sourceLocale: locale,
    taskType,
    provider,
    model,
    policyVersion,
    state,
    latencyMs,
    redactedErrorCode,
    outOfScopeAttemptCount,
    abstentionCount,
    draft: {
      id: draft.id,
      runId: draft.runId,
      taskType,
      allowedFields,
      sourceRefs,
      ambiguities,
      reviewStatus,
      createdAtUtc: draft.createdAtUtc
    },
    createdAtUtc: source.createdAtUtc
  };
}

function safeAssistanceMutation(value: unknown): JsonObject | null {
  const source = asObject(value);
  const id = safeIdentifier(source?.id);
  const statuses = new Set(["PendingReview", "PartiallyTransferred", "Rejected", "Invalidated"]);
  if (!id || typeof source?.reviewStatus !== "string" || !statuses.has(source.reviewStatus)) return null;
  return { id, reviewStatus: source.reviewStatus };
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

function assistanceProxyTimeoutMs(): number {
  const timeoutSetting = process.env.GEMINI_TIMEOUT_SECONDS?.trim();
  const configuredSeconds = timeoutSetting ? Number(timeoutSetting) : 15;
  const backendTimeoutSeconds = Number.isFinite(configuredSeconds)
    ? Math.min(30, Math.max(5, Math.trunc(configuredSeconds)))
    : 15;
  return (backendTimeoutSeconds + 5) * 1000;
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
  const isAssistanceExecution = isAssistanceExecutionProxyRequest(request.method, path);

  try {
    const upstream = await fetch(targetUrl, {
      method: request.method,
      headers,
      body: bodyText && bodyText.length > 0 ? bodyText : undefined,
      cache: "no-store",
      signal: AbortSignal.timeout(isAssistanceExecution ? assistanceProxyTimeoutMs() : 8000)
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

    if (path[0] === "assistance" || path[0] === "assistance-runs" || path[0] === "drafts"
      || path[2] === "assistance-runs") {
      const payload: unknown = await upstream.json().catch(() => null);
      const safePayload = path[0] === "assistance"
        ? safeAssistanceStatus(payload)
        : path[0] === "drafts"
          ? safeAssistanceMutation(payload)
          : safeAssistanceRun(payload);
      if (safePayload === null) {
        return genericErrorResponse(502, "invalid_assistance_response");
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
  } catch (caught) {
    if (isAssistanceExecution && caught instanceof Error && caught.name === "TimeoutError") {
      return genericErrorResponse(504, "assistance_timeout");
    }
    return NextResponse.json({ error: "service_unavailable" }, { status: 503 });
  }
}

export const GET = handleProxy;
export const POST = handleProxy;
export const PUT = handleProxy;
export const PATCH = handleProxy;
export const DELETE = handleProxy;
