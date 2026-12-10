import type { Metadata } from "next";
import type { ReactNode } from "react";
import "./styles.css";

export const metadata: Metadata = {
  title: "Dental Practice Workspace",
  description: "Phase 1 · Clinic setup and scoped access (synthetic-only)"
};

export default function Layout({ children }: { children: ReactNode }) {
  return (
    <html lang="en">
      <body>
        <header>
          <strong>Dental Practice Workspace</strong>
          <span>Phase 1 · Scoped access · Synthetic data</span>
        </header>
        {children}
      </body>
    </html>
  );
}
