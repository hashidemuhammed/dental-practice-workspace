import { NextRequest, NextResponse } from "next/server";
import {
  buildSessionCookieOptions,
  computeCookieMaxAgeSeconds,
  getApiOrigin,
  hasValidCsrfHeader
} from "../../../../../lib/api-config";
import type { SessionPayload } from "../../../../../lib/types";

type BackendLoginResponse = SessionPayload & {
  accessToken: string;
  tokenType: string;
  expiresAtUtc: string;
};

export async function POST(request: NextRequest) {
  if (!hasValidCsrfHeader(request)) {
    return NextResponse.json({ error: "csrf_validation_failed" }, { status: 403 });
  }

  let body: { login?: unknown; password?: unknown };
  try {
    body = await request.json();
  } catch {
    return NextResponse.json({ error: "invalid_request" }, { status: 400 });
  }

  const login = typeof body.login === "string" ? body.login.trim() : "";
  const password = typeof body.password === "string" ? body.password : "";
  if (!login || !password) {
    return NextResponse.json({ error: "invalid_credentials" }, { status: 401 });
  }

  try {
    const upstream = await fetch(new URL("/api/v1/auth/login", getApiOrigin()), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ login, password }),
      cache: "no-store",
      signal: AbortSignal.timeout(8000)
    });

    if (!upstream.ok) {
      const status = upstream.status === 429 ? 429 : 401;
      return NextResponse.json(
        { error: status === 429 ? "too_many_requests" : "invalid_credentials" },
        { status }
      );
    }

    const data: BackendLoginResponse = await upstream.json();
    const safeSession: SessionPayload & { expiresAtUtc: string } = {
      principal: data.principal,
      memberships: data.memberships,
      patientIdentity: data.patientIdentity,
      expiresAtUtc: data.expiresAtUtc
    };

    const response = NextResponse.json(safeSession, {
      status: 200,
      headers: { "Cache-Control": "no-store" }
    });

    response.cookies.set({
      ...buildSessionCookieOptions(request, computeCookieMaxAgeSeconds(data.expiresAtUtc)),
      value: data.accessToken
    });

    return response;
  } catch {
    return NextResponse.json({ error: "service_unavailable" }, { status: 503 });
  }
}
