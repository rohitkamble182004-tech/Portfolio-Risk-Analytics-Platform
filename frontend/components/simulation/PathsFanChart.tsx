import React from "react";
import { AreaChart, Area, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid, ReferenceLine } from "recharts";
import { ChartTooltip } from "./ChartTooltip";

/* ─── Paths fan chart from pathsSample ────────────────────────────────── */
export function PathsFanChart({ pathsSample, initialValue }: { pathsSample: number[][]; initialValue: number }) {
  if (!pathsSample || pathsSample.length === 0) {
    return (
      <div style={{ height: 260, display: "flex", alignItems: "center", justifyContent: "center", color: "var(--text-muted)" }}>
        No path data available
      </div>
    );
  }

  const numPaths = pathsSample.length;
  const numDays = pathsSample[0]?.length || 0;

  if (numDays === 0) {
    return (
      <div style={{ height: 260, display: "flex", alignItems: "center", justifyContent: "center", color: "var(--text-muted)" }}>
        No path data available
      </div>
    );
  }

  const step = Math.max(1, Math.floor(numDays / 60));

  const data = Array.from({ length: Math.ceil(numDays / step) }, (_, i) => {
    const t = i * step;
    const idx = Math.min(t, numDays - 1);

    const valuesAtDay = pathsSample.map(path => path[idx]).filter(v => v !== undefined && v !== null && Number.isFinite(v));

    if (valuesAtDay.length === 0) {
      return { day: t, p5: null, p25: null, p50: null, p75: null, p95: null };
    }

    const sorted = [...valuesAtDay].sort((a, b) => a - b);

    const p5 = sorted[Math.floor(0.05 * sorted.length)];
    const p25 = sorted[Math.floor(0.25 * sorted.length)];
    const p50 = sorted[Math.floor(0.50 * sorted.length)];
    const p75 = sorted[Math.floor(0.75 * sorted.length)];
    const p95 = sorted[Math.floor(0.95 * sorted.length)];

    return { day: t, p5, p25, p50, p75, p95 };
  });

  const fmtK = (v: number) => {
    if (!v || !Number.isFinite(v)) return "—";
    return new Intl.NumberFormat("en-US", { style: "currency", currency: "USD", notation: "compact", maximumFractionDigits: 1 }).format(v);
  };

  return (
    <div className="chart-container" style={{ height: 260 }}>
      <ResponsiveContainer width="100%" height="100%">
        <AreaChart data={data} margin={{ top: 8, right: 8, left: 4, bottom: 0 }}>
          <defs>
            <linearGradient id="gradP95" x1="0" y1="0" x2="0" y2="1">
              <stop offset="0%" stopColor="var(--cyan)" stopOpacity={0.15} />
              <stop offset="100%" stopColor="var(--cyan)" stopOpacity={0} />
            </linearGradient>
          </defs>
          <CartesianGrid stroke="var(--border-subtle)" strokeDasharray="3 3" vertical={false} />
          <XAxis
            dataKey="day"
            tick={{ fill: "var(--text-muted)", fontSize: 10, fontFamily: "DM Mono" }}
            axisLine={false}
            tickLine={false}
            tickFormatter={(v) => `D${v}`}
          />
          <YAxis
            tick={{ fill: "var(--text-muted)", fontSize: 10, fontFamily: "DM Mono" }}
            axisLine={false}
            tickLine={false}
            tickFormatter={fmtK}
            width={68}
          />
          <Tooltip content={<ChartTooltip />} />
          <ReferenceLine
            y={initialValue || 0}
            stroke="rgba(255,255,255,0.15)"
            strokeDasharray="4 4"
            label={{ value: "Initial", fill: "var(--text-muted)", fontSize: 10 }}
          />
          <Area type="monotone" dataKey="p95" name="P95" stroke="var(--cyan)" strokeWidth={1} fill="url(#gradP95)" dot={false} strokeDasharray="4 4" />
          <Area type="monotone" dataKey="p75" name="P75" stroke="var(--cyan)" strokeWidth={1.5} fill="rgba(0,229,204,0.05)" dot={false} />
          <Area type="monotone" dataKey="p50" name="P50 (Median)" stroke="var(--cyan)" strokeWidth={2.5} fill="none" dot={false} />
          <Area type="monotone" dataKey="p25" name="P25" stroke="var(--red-bright)" strokeWidth={1.5} fill="none" dot={false} />
          <Area type="monotone" dataKey="p5" name="P5" stroke="var(--red-bright)" strokeWidth={1} fill="none" dot={false} strokeDasharray="4 4" />
        </AreaChart>
      </ResponsiveContainer>
    </div>
  );
}