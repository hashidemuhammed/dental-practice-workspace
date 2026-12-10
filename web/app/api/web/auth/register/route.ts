import { NextRequest, NextResponse } from "next/server";
import { getApiOrigin, hasValidCsrfHeader } from "../../../../../lib/api-config";

export async function POST(request: NextRequest) {
  if (!hasValidCsrfHeader(request)) {
    return NextResponse.json({ error: "csrf_validation_failed" }, { status: 403 });
  }

  let body: { login?: unknown; fullName?: unknown; password?: unknown };
  try {
    body = await request.json();
  } catch {
    return NextResponse.json({ error: "invalid_registration_request" }, { status: 400 });
  }

  const login = typeof body.login === "string" ? body.login.trim() : "";
  const fullName = typeof body.fullName === "string" ? body.fullName.trim() : "";
  const password = typeof body.password === "string" ? body.password : "";

  if (!login || !fullName || !password) {
    return NextResponse.json({ error: "invalid_registration_request" }, { status: 400 });
  }

  try {
    const upstream = await fetch(new URL("/api/v1/auth/patients/register", getApiOrigin()), {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      // Forward strictly patient self-registration attributes only.
      body: JSON.stringify({ login, fullName, password }),
      cache: "no-store",
      signal: AbortSignal.timeout(8000)
    });

    const payload = await upstream.json().catch(() => ({ error: "registration_rejected" }));
    return NextResponse.json(payload, {
      status: upstream.status,
      headers: { "Cache-Control": "no-store" }
    });
  } catch {
    return NextResponse.json({ error: "service_unavailable" }, { status: 503 });
  }
}
