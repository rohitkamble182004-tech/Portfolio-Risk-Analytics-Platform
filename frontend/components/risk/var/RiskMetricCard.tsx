import React from "react";

/* ─── Risk Metric Card ──────────────────────────────────────────────────── */
export function RiskMetricCard({
  label,
  value,
  sub,
  color,
  tooltip,
}: {
  label: string;
  value: string | number;
  sub?: string;
  color?: string;
  tooltip?: string;
}) {
  return (
    <div className="risk-metric-card">
      <div className="risk-metric-card__label" title={tooltip}>
        {label}
        {tooltip && <span className="risk-metric-card__tooltip">ⓘ</span>}
      </div>
      <div className="risk-metric-card__value" style={color ? { color } : {}}>
        {value || "—"}
      </div>
      {sub && <div className="risk-metric-card__sub">{sub}</div>}
    </div>
  );
}