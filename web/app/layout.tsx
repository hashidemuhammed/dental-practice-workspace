import type { Metadata } from "next";
import type { ReactNode } from "react";
import "./styles.css";

export const metadata: Metadata = {
  title: "Dental Practice Workspace",
  description: "Synthetic Phase 0 foundation"
};

export default function Layout({ children }: { children: ReactNode }) {
  return <html lang="en"><body>
    <header><strong>Dental Practice Workspace</strong><span>Phase 0 · Synthetic data</span></header>
    {children}
  </body></html>;
}
