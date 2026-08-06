import React from "react";
import { safeNumber } from "../../utils/dataAdapter";

/* ─── Risk meter bar ────────────────────────────────────────────────────── */
export function RiskMeter({ value, max, color }: { value: number; max: number; color: string }) {
  const pct = Math.min((safeNumber(value) / safeNumber(max)) * 100, 100);
  return (
    <div className="risk-meter-track">
      <div
        className="risk-meter-fill"
        style={{
          width: `${pct}%`,
          background: color,
        }}
      />
    </div>
  );
}