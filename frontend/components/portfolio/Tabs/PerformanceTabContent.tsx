import React, { useEffect, useState } from "react";
import { apiClient } from "../../../services/apiClient";

type Point = { date: string; marketValue: number; returnPct: number };
type Resp = { status: string; reason?: string | null; range?: string; points: Point[] };

export function PerformanceTabContent({ portfolioId }: { portfolioId: string }) {
  const [range, setRange] = useState<"1M" | "3M" | "1Y" | "ALL">("3M");
  const [data, setData] = useState<Resp | null>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      setLoading(true); setError(null);
      try {
        const r = await apiClient.get<Resp>(`/portfolios/${portfolioId}/performance?range=${range}`);
        if (!cancelled) setData(r);
      } catch (e: any) {
        if (!cancelled) setError(e?.message || "Failed to load performance");
      } finally {
        if (!cancelled) setLoading(false);
      }
    })();
    return () => { cancelled = true; };
  }, [portfolioId, range]);

  const points = data?.points ?? [];
  const ok = data?.status === "ok" && points.length >= 2;
  const w = 800; const h = 220; const pad = 24;
  const vals = points.map(p => p.marketValue);
  const min = Math.min(...vals, 0); const max = Math.max(...vals, 1);
  const span = max - min || 1;
  const toX = (i: number) => pad + (i * (w - pad * 2)) / Math.max(points.length - 1, 1);
  const toY = (v: number) => h - pad - ((v - min) * (h - pad * 2)) / span;
  const path = points.map((p, i) => `${i === 0 ? "M" : "L"} ${toX(i).toFixed(1)} ${toY(p.marketValue).toFixed(1)}`).join(" ");

  return (
    <div>
      <div style={{ display: "flex", gap: 8, marginBottom: 12, alignItems: "center", flexWrap: "wrap" }}>
        {(["1M", "3M", "1Y", "ALL"] as const).map(r => (
          <button key={r} className={`btn btn-sm ${range === r ? "btn-primary" : "btn-secondary"}`} onClick={() => setRange(r)}>{r}</button>
        ))}
        <span style={{ color: "var(--text-muted,#6b7280)", fontSize: 12, marginLeft: 8 }}>Valuation from stored daily prices (delayed/EOD). No fabricated series.</span>
      </div>

      {loading && <div className="empty-state"><p>Loading performance…</p></div>}
      {!loading && error && <div className="empty-state"><h3>Could not load performance</h3><p>{error}</p></div>}
      {!loading && !error && !ok && (
        <div className="empty-state">
          <div className="empty-state__icon">📈</div>
          <h3>{data?.status === "insufficient_data" ? "Insufficient data" : "No valuation history yet"}</h3>
          <p>{data?.reason || "Performance series will appear once daily prices are stored for this portfolio's holdings."}</p>
        </div>
      )}
      {!loading && !error && ok && (
        <div style={{ background: "var(--bg-elevated,#0e1120)", border: "1px solid var(--border-subtle,rgba(255,255,255,0.08))", borderRadius: 12, padding: 16 }}>
          <div style={{ display: "flex", justifyContent: "space-between", marginBottom: 8, gap: 12, flexWrap: "wrap" }}>
            <div style={{ color: "var(--text-primary,#eef0f8)", fontWeight: 600 }}>Portfolio value ({range})</div>
            <div style={{ color: "var(--text-secondary,#9aa3b2)", fontSize: 13 }}>
              {points[0].date} → {points[points.length - 1].date} · Return {points[points.length - 1].returnPct >= 0 ? "+" : ""}{points[points.length - 1].returnPct.toFixed(2)}%
            </div>
          </div>
          <svg viewBox={`0 0 ${w} ${h}`} style={{ width: "100%", height: 240, display: "block" }} role="img" aria-label="Portfolio performance chart">
            <line x1={pad} y1={h - pad} x2={w - pad} y2={h - pad} stroke="rgba(255,255,255,0.12)" />
            <line x1={pad} y1={pad} x2={pad} y2={h - pad} stroke="rgba(255,255,255,0.12)" />
            <path d={path} fill="none" stroke="#3b82f6" strokeWidth="2.2" />
            {points.map((p, i) => (
              <circle key={p.date} cx={toX(i)} cy={toY(p.marketValue)} r={points.length < 40 ? 2.5 : 0} fill="#3b82f6">
                <title>{p.date}: ${p.marketValue.toFixed(2)} ({p.returnPct.toFixed(2)}%)</title>
              </circle>
            ))}
          </svg>
          <div style={{ display: "flex", justifyContent: "space-between", color: "var(--text-muted,#6b7280)", fontSize: 12, marginTop: 4 }}>
            <span>${min.toFixed(2)}</span><span>${max.toFixed(2)}</span>
          </div>
        </div>
      )}
    </div>
  );
}
