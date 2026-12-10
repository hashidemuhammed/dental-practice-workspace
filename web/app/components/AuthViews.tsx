"use client";

import { useState, type FormEvent } from "react";
import { CSRF_HEADER_VALUE } from "../../lib/api-config";
import type { RegisterPatientResponse, SessionPayload } from "../../lib/types";

type DemoIdentity = {
  login: string;
  role: string;
  scope: string;
};

const DEMO_IDENTITIES: readonly DemoIdentity[] = [
  { login: "admin.clinica", role: "ClinicAdmin", scope: "Clinic A (setup & staff only, zero clinical access)" },
  { login: "reception.clinica", role: "Receptionist", scope: "Clinic A (read-only staff roster)" },
  { login: "dentist.clinica", role: "Dentist", scope: "Clinic A (team roster & clinical scope)" },
  { login: "dual.clinician", role: "Dual-Role Staff", scope: "Clinic A Dentist + Clinic B Receptionist" },
  { login: "admin.clinicb", role: "ClinicAdmin", scope: "Clinic B (setup & staff only)" },
  { login: "dentist.clinicb", role: "Dentist", scope: "Clinic B (team roster & clinical scope)" },
  { login: "reviewer.platform", role: "PlatformReviewer", scope: "Platform redacted audit viewer" },
  { login: "patient.clinica", role: "Demo Patient", scope: "Clinic A patient grant" },
  { login: "patient.clinicb", role: "Demo Patient", scope: "Clinic B patient grant" }
];

type AuthViewsProps = {
  sessionExpiredBanner: boolean;
  onAuthenticated: (session: SessionPayload) => void;
};

export function AuthViews({ sessionExpiredBanner, onAuthenticated }: AuthViewsProps) {
  const [loginUsername, setLoginUsername] = useState("");
  const [loginPassword, setLoginPassword] = useState("");
  const [loginError, setLoginError] = useState<string | null>(null);
  const [loginPending, setLoginPending] = useState(false);

  const [regUsername, setRegUsername] = useState("");
  const [regFullName, setRegFullName] = useState("");
  const [regPassword, setRegPassword] = useState("");
  const [regError, setRegError] = useState<string | null>(null);
  const [regSuccess, setRegSuccess] = useState<string | null>(null);
  const [regPending, setRegPending] = useState(false);

  async function handleLoginSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setLoginError(null);
    setLoginPending(true);

    try {
      const response = await fetch("/api/web/auth/login", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify({ login: loginUsername, password: loginPassword })
      });

      if (!response.ok) {
        if (response.status === 429) {
          setLoginError("Too many sign-in attempts. Please wait a moment and try again.");
        } else if (response.status === 503) {
          setLoginError("Authentication service is currently unavailable.");
        } else {
          setLoginError("Invalid credentials.");
        }
        return;
      }

      const payload: SessionPayload = await response.json();
      setLoginPassword("");
      onAuthenticated(payload);
    } catch {
      setLoginError("Unable to reach the authentication service.");
    } finally {
      setLoginPending(false);
    }
  }

  async function handleRegisterSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setRegError(null);
    setRegSuccess(null);
    setRegPending(true);

    try {
      const response = await fetch("/api/web/auth/register", {
        method: "POST",
        headers: {
          "Content-Type": "application/json",
          "X-Requested-With": CSRF_HEADER_VALUE
        },
        body: JSON.stringify({
          login: regUsername,
          fullName: regFullName,
          password: regPassword
        })
      });

      if (!response.ok) {
        if (response.status === 409) {
          setRegError("Unable to register with that login identifier.");
        } else if (response.status === 429) {
          setRegError("Too many registration attempts. Please wait and try again.");
        } else if (response.status === 400) {
          setRegError("Registration rejected. Ensure password has 8+ characters with upper, lower, digit, and symbol.");
        } else {
          setRegError("Patient registration could not be completed.");
        }
        return;
      }

      const created: RegisterPatientResponse = await response.json();
      setRegPassword("");
      setRegSuccess(`Patient account "${created.login}" created with PatientIdentity scope only. Sign in to continue.`);
      setLoginUsername(created.login);
    } catch {
      setRegError("Unable to reach the registration service.");
    } finally {
      setRegPending(false);
    }
  }

  return (
    <div className="stack">
      {sessionExpiredBanner && (
        <div className="alert alert-danger" role="alert">
          <strong>Session expired or revoked:</strong> Please sign in again to verify your active clinic scope.
        </div>
      )}

      <div className="grid-two">
        <section aria-labelledby="signin-heading">
          <h2 id="signin-heading">Sign in</h2>
          <p className="muted">
            Sign in with a clinic staff, reviewer, or patient account. Access tokens are stored strictly in an HttpOnly server cookie.
          </p>
          <form onSubmit={handleLoginSubmit} className="form-stack">
            <label className="field">
              <span>Login</span>
              <input
                type="text"
                name="login"
                autoComplete="username"
                required
                value={loginUsername}
                onChange={(e) => setLoginUsername(e.target.value)}
                placeholder="e.g. admin.clinica"
              />
            </label>
            <label className="field">
              <span>Password</span>
              <input
                type="password"
                name="password"
                autoComplete="current-password"
                required
                value={loginPassword}
                onChange={(e) => setLoginPassword(e.target.value)}
              />
            </label>
            {loginError && (
              <p className="alert alert-danger" role="alert">
                {loginError}
              </p>
            )}
            <button type="submit" className="btn btn-primary" disabled={loginPending}>
              {loginPending ? "Signing in..." : "Sign in"}
            </button>
          </form>
        </section>

        <section aria-labelledby="register-heading">
          <h2 id="register-heading">Patient self-registration</h2>
          <p className="muted">
            Create an independent patient identity without staff assistance. Self-registration grants PatientIdentity scope only.
          </p>
          <form onSubmit={handleRegisterSubmit} className="form-stack">
            <label className="field">
              <span>Patient login</span>
              <input
                type="text"
                name="patientLogin"
                autoComplete="username"
                required
                value={regUsername}
                onChange={(e) => setRegUsername(e.target.value)}
                placeholder="e.g. alex.patient"
              />
            </label>
            <label className="field">
              <span>Full name</span>
              <input
                type="text"
                name="fullName"
                autoComplete="name"
                required
                value={regFullName}
                onChange={(e) => setRegFullName(e.target.value)}
                placeholder="e.g. Alex Taylor"
              />
            </label>
            <label className="field">
              <span>Password</span>
              <input
                type="password"
                name="patientPassword"
                autoComplete="new-password"
                required
                value={regPassword}
                onChange={(e) => setRegPassword(e.target.value)}
                placeholder="Min 8 chars, upper, lower, digit, symbol"
              />
            </label>
            {regError && (
              <p className="alert alert-danger" role="alert">
                {regError}
              </p>
            )}
            {regSuccess && (
              <p className="alert alert-success" role="status">
                {regSuccess}
              </p>
            )}
            <button type="submit" className="btn btn-secondary" disabled={regPending}>
              {regPending ? "Registering..." : "Register patient account"}
            </button>
          </form>
        </section>
      </div>

      <section aria-labelledby="demo-helper-heading">
        <h2 id="demo-helper-heading">Synthetic demo identities</h2>
        <p className="muted">
          Local synthetic-only seeded accounts for Phase 1 walkthroughs (demo password: <code>DemoClinic#2026!</code>). Selecting an identity fills only the login field; no tokens are embedded in the client.
        </p>
        <div className="table-scroll">
          <table>
            <thead>
              <tr>
                <th>Login</th>
                <th>Role</th>
                <th>Authorized scope</th>
                <th>Action</th>
              </tr>
            </thead>
            <tbody>
              {DEMO_IDENTITIES.map((item) => (
                <tr key={item.login}>
                  <td><code>{item.login}</code></td>
                  <td><span className="badge badge-neutral">{item.role}</span></td>
                  <td>{item.scope}</td>
                  <td>
                    <button
                      type="button"
                      className="btn btn-small"
                      onClick={() => {
                        setLoginUsername(item.login);
                        setLoginError(null);
                      }}
                    >
                      Fill login
                    </button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </section>
    </div>
  );
}
