import React from "react";

/* ─── Custom tooltip ────────────────────────────────────────────────────── */
export function ChartTooltip({ active, payload, label }: any) {
  if (!active || !payload?.length) return null;
  return (
    <div
      style={{
        background: "var(--bg-overlay)",
        border: "1px solid var(--border-base)",
        borderRadius: 8,
        padding: "10px 14px",
        fontFamily: "var(--font-mono)",
        fontSize: 12,
      }}
    >
      <div style={{ color: "var(--text-muted)", marginBottom: 4 }}>Day {label}</div>
      {payload.map((p: any) => (
        <div key={p.dataKey} style={{ color: p.color }}>
          {p.name}: {new Intl.NumberFormat("en-US", { style: "currency", currency: "USD", notation: "compact" }).format(p.value)}
        </div>
      ))}
    </div>
  );
}