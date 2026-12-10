import { NextRequest, NextResponse } from "next/server";
import { buildSessionCookieOptions, hasValidCsrfHeader } from "../../../../../lib/api-config";

export async function POST(request: NextRequest) {
  if (!hasValidCsrfHeader(request)) {
    return NextResponse.json({ error: "csrf_validation_failed" }, { status: 403 });
  }

  const response = NextResponse.json(
    { signedOut: true },
    { status: 200, headers: { "Cache-Control": "no-store" } }
  );

  response.cookies.set({
    ...buildSessionCookieOptions(request, 0),
    value: ""
  });

  return response;
}
