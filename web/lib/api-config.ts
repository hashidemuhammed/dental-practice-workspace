import type { NextRequest } from "next/server";

export const SESSION_COOKIE_NAME = "dpw_session";
export const CSRF_HEADER_NAME = "x-requested-with";
export const CSRF_HEADER_VALUE = "DentalWorkspace";

export function getApiOrigin(): string {
  return process.env.DENTAL_API_ORIGIN ?? "http://127.0.0.1:8000";
}

export function hasValidCsrfHeader(request: NextRequest): boolean {
  return request.headers.get(CSRF_HEADER_NAME) === CSRF_HEADER_VALUE;
}

export function isHttpsRequest(request: NextRequest): boolean {
  const forwardedProto = request.headers.get("x-forwarded-proto");
  if (forwardedProto) {
    return forwardedProto.split(",")[0]?.trim().toLowerCase() === "https";
  }
  return request.nextUrl.protocol === "https:";
}

export function buildSessionCookieOptions(request: NextRequest, maxAgeSeconds: number) {
  return {
    name: SESSION_COOKIE_NAME,
    httpOnly: true,
    sameSite: "strict" as const,
    secure: isHttpsRequest(request),
    path: "/",
    maxAge: maxAgeSeconds
  };
}

export function computeCookieMaxAgeSeconds(expiresAtUtc?: string): number {
  if (!expiresAtUtc) return 900;
  const expiresMs = Date.parse(expiresAtUtc);
  if (Number.isNaN(expiresMs)) return 900;
  const seconds = Math.floor((expiresMs - Date.now()) / 1000);
  return seconds > 0 ? seconds : 60;
}

const UUID_ROUTE = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";
const P05_DOWNLOAD_PATTERN = new RegExp(`^documents/${UUID_ROUTE}/download$`);
const ASSISTANCE_EXECUTION_PATTERN = new RegExp(`^encounters/${UUID_ROUTE}/assistance-runs$`);
const ASSISTANCE_PROXY_ROUTES: readonly { method: string; pattern: RegExp }[] = [
  { method: "GET", pattern: /^assistance\/status$/ },
  { method: "POST", pattern: ASSISTANCE_EXECUTION_PATTERN },
  { method: "GET", pattern: new RegExp(`^assistance-runs/${UUID_ROUTE}$`) },
  { method: "POST", pattern: new RegExp(`^drafts/${UUID_ROUTE}/accept-note-fields$`) },
  { method: "POST", pattern: new RegExp(`^drafts/${UUID_ROUTE}/review-literal-fields$`) },
  { method: "POST", pattern: new RegExp(`^drafts/${UUID_ROUTE}/reject$`) }
];

const P05_PROXY_ROUTES: readonly { method: string; pattern: RegExp }[] = [
  { method: "POST", pattern: new RegExp(`^approved-prescriptions/${UUID_ROUTE}/render$`) },
  { method: "GET", pattern: new RegExp(`^documents/${UUID_ROUTE}/status$`) },
  { method: "GET", pattern: /^patient\/documents$/ },
  { method: "GET", pattern: P05_DOWNLOAD_PATTERN }
];

const ALLOWED_PROXY_PATTERNS: readonly RegExp[] = [
  /^session$/,
  /^foundation\/summary$/,
  /^audit$/,
  /^clinics\/\d+\/staff$/,
  /^clinics\/\d+\/staff\/[0-9a-fA-F-]+$/,
  /^clinics\/\d+\/settings$/,
  /^clinics\/\d+\/clinical-access$/,
  /^clinics\/\d+\/patient-access$/,
  /^public\/clinics$/,
  /^clinics\/\d+\/available-slots$/,
  /^appointments$/,
  /^appointments\/mine$/,
  /^appointments\/[0-9a-fA-F-]+$/,
  /^appointments\/[0-9a-fA-F-]+\/(reschedule|cancel|check-in)$/,
  /^encounters$/,
  /^encounters\/[0-9a-fA-F-]+$/,
  /^encounters\/[0-9a-fA-F-]+\/revisions$/,
  /^prescriptions$/,
  /^prescriptions\/[0-9a-fA-F-]+\/(draft|review|reject|approve|amend)$/,
  /^reception\/queue$/,
  /^reception\/patients$/,
  /^clinics\/\d+\/care-grants$/,
  /^clinics\/\d+\/care-grants\/[0-9a-fA-F-]+\/revoke$/,
  /^clinic-patients$/,
  /^clinic-patients\/[0-9a-fA-F-]+\/(demographics|chart)$/,
  /^patient\/registrations$/,
  /^patient\/history-reports$/,
  /^chart\/[0-9a-fA-F-]+\/(verify|history)$/,
  ...P05_PROXY_ROUTES.map(route => route.pattern),
  ...ASSISTANCE_PROXY_ROUTES.map(route => route.pattern)
];

const PUBLIC_GET_PATTERNS: readonly RegExp[] = [
  /^public\/clinics$/,
  /^clinics\/\d+\/available-slots$/
];

const DISALLOWED_GEO_QUERY_PARAMS = new Set([
  "lat",
  "lng",
  "lon",
  "long",
  "latitude",
  "longitude",
  "coords",
  "coord",
  "location",
  "geo",
  "userlat",
  "userlng",
  "userlon",
  "userlocation"
]);

export function resolveSafeBackendPath(segments: string[] | undefined, method?: string): string | null {
  if (!segments || segments.length === 0) return null;

  for (const segment of segments) {
    if (!segment || segment === "." || segment === ".." || segment.includes("\\") || segment.includes(":")) {
      return null;
    }
  }

  const joined = segments.join("/");
  if (!ALLOWED_PROXY_PATTERNS.some((pattern) => pattern.test(joined))) {
    return null;
  }

  const p05Route = P05_PROXY_ROUTES.find(route => route.pattern.test(joined));
  if (p05Route && method && p05Route.method !== method) {
    return null;
  }

  const assistanceRoute = ASSISTANCE_PROXY_ROUTES.find(route => route.pattern.test(joined));
  if (assistanceRoute && assistanceRoute.method !== method) {
    return null;
  }

  return `/api/v1/${joined}`;
}

export function isAssistanceExecutionProxyRequest(method: string, segments: string[] | undefined): boolean {
  return method === "POST"
    && Boolean(segments && ASSISTANCE_EXECUTION_PATTERN.test(segments.join("/")));
}

export function isProtectedDocumentDownload(segments: string[] | undefined): boolean {
  return Boolean(segments && P05_DOWNLOAD_PATTERN.test(segments.join("/")));
}

export function isProtectedDocumentProxyPath(segments: string[] | undefined): boolean {
  return Boolean(segments && P05_PROXY_ROUTES.some(route => route.pattern.test(segments.join("/"))));
}

export function isPublicProxyRequest(method: string, segments: string[] | undefined): boolean {
  if (method !== "GET" || !segments || segments.length === 0) return false;
  const joined = segments.join("/");
  return PUBLIC_GET_PATTERNS.some((pattern) => pattern.test(joined));
}

export function hasDisallowedGeoQueryParam(searchParams: URLSearchParams): boolean {
  for (const key of searchParams.keys()) {
    if (DISALLOWED_GEO_QUERY_PARAMS.has(key.trim().toLowerCase())) {
      return true;
    }
  }
  return false;
}
