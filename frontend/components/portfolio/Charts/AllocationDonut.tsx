import React, { useState } from "react";
import { PieChart, Pie, Cell, ResponsiveContainer } from "recharts";
import { safeNumber } from "../../../utils/dataAdapter";

/* ─── Allocation donut ──────────────────────────────────────────────────── */
export const DONUT_COLORS = [
  "#00e5cc", "#4d7cfe", "#8b5cf6", "#f59e0b",
  "#22c55e", "#fb923c", "#38bdf8", "#f472b6",
];

export function AllocationDonut({ holdings }: { holdings: any[] }) {
  const total = holdings.reduce((s, h) => s + safeNumber(h.marketValue), 0);
  const data = holdings.map((h) => ({
    name: h.ticker,
    value: safeNumber(h.marketValue),
    pct: total > 0 ? ((safeNumber(h.marketValue) / total) * 100).toFixed(1) : "0",
  }));

  const [active, setActive] = useState<string | null>(null);

  return (
    <div className="allocation-donut">
      <div className="allocation-donut__chart">
        <ResponsiveContainer width="100%" height="100%">
          <PieChart>
            <Pie
              data={data}
              cx="50%"
              cy="50%"
              innerRadius={52}
              outerRadius={80}
              dataKey="value"
              strokeWidth={0}
              onMouseEnter={(d) => setActive(d.name)}
              onMouseLeave={() => setActive(null)}
            >
              {data.map((entry, i) => (
                <Cell
                  key={entry.name}
                  fill={DONUT_COLORS[i % DONUT_COLORS.length]}
                  opacity={active && active !== entry.name ? 0.35 : 1}
                />
              ))}
            </Pie>
          </PieChart>
        </ResponsiveContainer>
      </div>
      <div className="allocation-donut__legend">
        {data.slice(0, 8).map((d, i) => (
          <div
            key={d.name}
            className="allocation-donut__legend-item"
            onMouseEnter={() => setActive(d.name)}
            onMouseLeave={() => setActive(null)}
          >
            <div
              className="allocation-donut__legend-color"
              style={{ background: DONUT_COLORS[i % DONUT_COLORS.length] }}
            />
            <span className="allocation-donut__legend-name">{d.name}</span>
            <span className="allocation-donut__legend-pct">{d.pct}%</span>
          </div>
        ))}
      </div>
    </div>
  );
}