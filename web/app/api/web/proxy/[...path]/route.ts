import { NextRequest, NextResponse } from "next/server";
import {
  buildSessionCookieOptions,
  getApiOrigin,
  hasDisallowedGeoQueryParam,
  hasValidCsrfHeader,
  isPublicProxyRequest,
  resolveSafeBackendPath,
  SESSION_COOKIE_NAME
} from "../../../../../lib/api-config";

type RouteContext = {
  params: Promise<{ path: string[] }>;
};

const STATE_CHANGING_METHODS = new Set(["POST", "PUT", "PATCH", "DELETE"]);

async function handleProxy(request: NextRequest, context: RouteContext) {
  if (STATE_CHANGING_METHODS.has(request.method) && !hasValidCsrfHeader(request)) {
    return NextResponse.json({ error: "csrf_validation_failed" }, { status: 403 });
  }

  if (hasDisallowedGeoQueryParam(request.nextUrl.searchParams)) {
    return NextResponse.json({ error: "geolocation_query_disallowed" }, { status: 400 });
  }

  const { path } = await context.params;
  const backendPath = resolveSafeBackendPath(path);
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

    const text = await upstream.text();
    const response = new NextResponse(text, {
      status: upstream.status,
      headers: {
        "Content-Type": upstream.headers.get("content-type") ?? "application/json",
        "Cache-Control": "no-store"
      }
    });

    if (upstream.status === 401 && !isPublic) {
      response.cookies.set({
        ...buildSessionCookieOptions(request, 0),
        value: ""
      });
    }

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
