import React from "react";
import { BarChart, Bar, XAxis, YAxis, Tooltip, ResponsiveContainer, CartesianGrid } from "recharts";
import { safeNumber, safeCurrency } from "../../../utils/dataAdapter";

/* ─── Stress Test Result ────────────────────────────────────────────────── */
export function StressResult({ portfolio, scenario, result }: any) {
  if (!result) return null;

  const totalValue = safeNumber(portfolio?.totalValue || 0);
  const lossAmount = safeNumber(result.lossAmount);
  const lossPct = safeNumber(result.lossPct);

  return (
    <div className="stress-result">
      <div className="stress-result__header">
        <h3>Scenario Impact Analysis</h3>
        <span className="badge badge-cyan">{scenario.name}</span>
      </div>

      <div className="stress-result__grid">
        <div className="stress-result__stat">
          <div className="stress-result__label">Portfolio Value</div>
          <div className="stress-result__value">{safeCurrency(totalValue)}</div>
        </div>
        <div className="stress-result__stat">
          <div className="stress-result__label">Estimated Loss</div>
          <div className="stress-result__value" style={{ color: lossAmount < 0 ? "var(--red-bright)" : "var(--green-bright)" }}>
            {lossAmount < 0 ? "-" : "+"}{safeCurrency(Math.abs(lossAmount))}
          </div>
        </div>
        <div className="stress-result__stat">
          <div className="stress-result__label">Loss Percentage</div>
          <div className="stress-result__value" style={{ color: lossPct < 0 ? "var(--red-bright)" : "var(--green-bright)" }}>
            {lossPct < 0 ? "-" : "+"}{Math.abs(lossPct).toFixed(2)}%
          </div>
        </div>
      </div>

      {/* Impact Chart */}
      {result.holdings && result.holdings.length > 0 && (
        <div className="stress-result__chart">
          <div className="card-title" style={{ marginBottom: 8 }}>Holding Impact</div>
          <div style={{ width: "100%", height: 200 }}>
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={result.holdings} layout="vertical" margin={{ left: 0, right: 8 }}>
                <CartesianGrid horizontal={false} stroke="var(--border-subtle)" strokeDasharray="3 3" />
                <XAxis
                  type="number"
                  tickFormatter={(v) => `${v}%`}
                  tick={{ fill: "var(--text-muted)", fontSize: 9, fontFamily: "var(--font-mono)" }}
                  axisLine={false}
                  tickLine={false}
                />
                <YAxis
                  type="category"
                  dataKey="ticker"
                  tick={{ fill: "var(--text-secondary)", fontSize: 10, fontFamily: "var(--font-mono)" }}
                  axisLine={false}
                  tickLine={false}
                  width={50}
                />
                <Tooltip
                  contentStyle={{
                    background: "var(--bg-overlay)",
                    border: "1px solid var(--border-base)",
                    borderRadius: 8,
                    fontFamily: "var(--font-mono)",
                    fontSize: 11,
                  }}
                  formatter={(v: any) => [`${v}%`, "Impact"]}
                />
                <Bar
                  dataKey="impactPct"
                  fill="var(--red-bright)"
                  radius={[0, 3, 3, 0]}
                  maxBarSize={14}
                />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </div>
      )}
    </div>
  );
}