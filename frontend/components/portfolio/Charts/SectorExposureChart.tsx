import React from "react";
import { BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid } from "recharts";
import { safeNumber } from "../../../utils/dataAdapter";

/* ─── Exposure by Sector ─────────────────────────────────────────────────── */
export function SectorExposureChart({ holdings }: { holdings: any[] }) {
  if (!Array.isArray(holdings) || holdings.length === 0) {
    return (
      <div className="empty-state" style={{ padding: "1.5rem 0" }}>
        <p style={{ fontSize: "0.82rem" }}>Add holdings to see sector exposure.</p>
      </div>
    );
  }

  const bySector: Record<string, number> = {};
  const total = holdings.reduce((s, h) => s + safeNumber(h.marketValue), 0);
  holdings.forEach((h) => {
    const key = h.sector || h.assetClass || "Other";
    bySector[key] = (bySector[key] || 0) + safeNumber(h.marketValue);
  });

  const data = Object.entries(bySector)
    .map(([sector, val]) => ({
      sector,
      pct: total > 0 ? parseFloat(((val / total) * 100).toFixed(1)) : 0,
    }))
    .sort((a, b) => b.pct - a.pct);

  return (
    <ResponsiveContainer width="100%" height={Math.max(120, data.length * 34)}>
      <BarChart data={data} layout="vertical" margin={{ left: 0, right: 8 }}>
        <CartesianGrid horizontal={false} stroke="var(--border-subtle)" strokeDasharray="3 3" />
        <XAxis
          type="number"
          tickFormatter={(v) => `${v}%`}
          tick={{ fill: "var(--text-muted)", fontSize: 10, fontFamily: "var(--font-mono)" }}
          axisLine={false}
          tickLine={false}
        />
        <YAxis
          type="category"
          dataKey="sector"
          tick={{ fill: "var(--text-secondary)", fontSize: 11, fontFamily: "var(--font-mono)" }}
          axisLine={false}
          tickLine={false}
          width={90}
        />
        <Tooltip
          cursor={{ fill: "rgba(255,255,255,0.03)" }}
          contentStyle={{
            background: "var(--bg-overlay)",
            border: "1px solid var(--border-base)",
            borderRadius: 8,
            fontFamily: "var(--font-mono)",
            fontSize: 12,
            color: "var(--text-primary)",
          }}
          formatter={(v: any) => [`${v}%`, "Exposure"]}
        />
        <Bar dataKey="pct" fill="var(--cyan)" radius={[0, 3, 3, 0]} maxBarSize={14} />
      </BarChart>
    </ResponsiveContainer>
  );
}