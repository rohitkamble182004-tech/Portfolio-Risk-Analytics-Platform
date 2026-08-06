import React, { useMemo } from "react";
import { AreaChart, Area, ResponsiveContainer } from "recharts";

/* ─── Sparkline data generator ──────────────────────────────────────────── */
export function mockSparkline(seed: number, len = 20) {
  const data: { v: number }[] = [];
  let v = 100 + (seed % 30);
  for (let i = 0; i < len; i++) {
    v += (Math.sin(i * seed * 0.4) * 2.5) + ((Math.random() - 0.48) * 3);
    data.push({ v: Math.max(60, v) });
  }
  return data;
}

/* ─── Mini sparkline component ──────────────────────────────────────────── */
export function Sparkline({ seed, positive }: { seed: number; positive: boolean }) {
  const data = useMemo(() => mockSparkline(seed), [seed]);
  const color = positive ? "var(--green-bright)" : "var(--red-bright)";
  return (
    <ResponsiveContainer width="100%" height={48}>
      <AreaChart data={data} margin={{ top: 4, right: 0, left: 0, bottom: 0 }}>
        <defs>
          <linearGradient id={`sg-${seed}`} x1="0" y1="0" x2="0" y2="1">
            <stop offset="5%" stopColor={color} stopOpacity={0.18} />
            <stop offset="95%" stopColor={color} stopOpacity={0} />
          </linearGradient>
        </defs>
        <Area
          type="monotone"
          dataKey="v"
          stroke={color}
          strokeWidth={1.5}
          fill={`url(#sg-${seed})`}
          dot={false}
          isAnimationActive={false}
        />
      </AreaChart>
    </ResponsiveContainer>
  );
}