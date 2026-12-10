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

const ALLOWED_PROXY_PATTERNS: readonly RegExp[] = [
  /^session$/,
  /^foundation\/summary$/,
  /^audit$/,
  /^clinics\/\d+\/staff$/,
  /^clinics\/\d+\/staff\/[0-9a-fA-F-]+$/,
  /^clinics\/\d+\/settings$/,
  /^clinics\/\d+\/clinical-access$/,
  /^clinics\/\d+\/patient-access$/
];

export function resolveSafeBackendPath(segments: string[] | undefined): string | null {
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

  return `/api/v1/${joined}`;
}
