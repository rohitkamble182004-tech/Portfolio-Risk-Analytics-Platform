import React from "react";
import { safeNumber } from "../../utils/dataAdapter";

/* ─── Stat card (upgraded to match risk-metric-card pattern) ──────────── */
export function StatCard({
  label,
  value,
  sub,
  accent,
  delta,
  deltaLabel,
}: {
  label: string;
  value: string;
  sub?: string;
  accent?: string;
  delta?: number;
  deltaLabel?: string;
}) {
  const isPos = (safeNumber(delta) ?? 0) >= 0;
  return (
    <div className="stat-card">
      <div className="stat-card__label">{label}</div>
      <div className="stat-card__value" style={accent ? { color: accent } : {}}>
        {value || "—"}
      </div>
      {delta !== undefined && delta !== null && !isNaN(delta) ? (
        <div className="stat-card__delta" style={{ color: isPos ? "var(--green-bright)" : "var(--red-bright)" }}>
          {isPos ? "▲" : "▼"} {Math.abs(delta).toFixed(2)}%
          {deltaLabel && <span className="stat-card__delta-label">{deltaLabel}</span>}
        </div>
      ) : sub ? (
        <div className="stat-card__sub">{sub}</div>
      ) : null}
    </div>
  );
}