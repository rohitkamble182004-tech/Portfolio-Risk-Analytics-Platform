import React from "react";

/* ─── Metric row ────────────────────────────────────────────────────────── */
export function MetricRow({
  label,
  value,
  color,
  tooltip,
}: {
  label: string;
  value: string | number;
  color?: string;
  tooltip?: string;
}) {
  return (
    <div className="metric-row">
      <span className="metric-row__label" title={tooltip}>
        {label}
        {tooltip && <span className="metric-row__tooltip">?</span>}
      </span>
      <span
        className="metric-row__value"
        style={{ color: color || "var(--text-primary)" }}
      >
        {value}
      </span>
    </div>
  );
}