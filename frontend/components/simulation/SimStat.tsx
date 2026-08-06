import React from "react";

/* ─── Result stat block ─────────────────────────────────────────────────── */
export function SimStat({ label, value, accent }: { label: string; value: string; accent?: string }) {
  return (
    <div style={{ background: "var(--bg-elevated)", borderRadius: "var(--r-lg)", padding: "14px 16px" }}>
      <div style={{ fontSize: "0.68rem", textTransform: "uppercase", letterSpacing: "0.09em", color: "var(--text-muted)", fontFamily: "var(--font-mono)", marginBottom: 4 }}>
        {label}
      </div>
      <div style={{ fontFamily: "var(--font-mono)", fontSize: "1.2rem", fontWeight: 500, color: accent || "var(--text-primary)" }}>
        {value}
      </div>
    </div>
  );
}