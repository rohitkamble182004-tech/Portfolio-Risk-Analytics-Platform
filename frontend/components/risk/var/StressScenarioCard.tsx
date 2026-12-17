import React, { useMemo, useState } from "react";
import { simulationApi } from "../../../services/simulationApi";
import type { Holding } from "../../../types/portfolio";

export function StressScenarioCard({ holdings, totalValue, portfolioId }: { holdings: Holding[]; totalValue: number; portfolioId: string | null; }) {
  const [shockPct, setShockPct] = useState(-10);
  const [simResult, setSimResult] = useState<any>(null);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const rows = useMemo(() => {
    const tv = totalValue || holdings.reduce((s, h) => s + (h.marketValue || 0), 0);
    return holdings
      .map((h) => {
        const mv = h.marketValue || 0;
        const weight = tv > 0 ? mv / tv : 0;
        const impact = mv * (shockPct / 100);
        return { ticker: h.ticker, name: h.name, currency: h.currency || "USD", marketValue: mv, weight, impact };
      })
      .sort((a, b) => Math.abs(b.impact) - Math.abs(a.impact));
  }, [holdings, totalValue, shockPct]);

  const totalImpact = rows.reduce((s, r) => s + r.impact, 0);

  const runSimulation = async () => {
    if (!portfolioId || holdings.length === 0) return;
    setLoading(true); setError(null);
    try {
      const valid = holdings.filter((h) => h.ticker && (h.marketValue || 0) > 0);
      const total = valid.reduce((s, h) => s + (h.marketValue || 0), 0);
      const weights = valid.map((h) => (total > 0 ? (h.marketValue || 0) / total : 1 / valid.length));
      const res = await simulationApi.run({
        tickers: valid.map((h) => h.ticker),
        weights,
        portfolio_value: total || 100000,
        num_simulations: 1000,
        time_horizon: 21,
        confidence_level: 0.95,
        random_seed: 42,
      });
      setSimResult(res);
    } catch (e: any) {
      setError(e?.message || "Simulation failed");
    } finally {
      setLoading(false);
    }
  };

  return (
    <div className="stress-card">
      <div className="stress-header">
        <div>
          <h3>Stress scenario (hypothetical)</h3>
          <p>Estimated impact of a market shock. Clearly labeled as hypothetical — not a forecast.</p>
        </div>
        <div className="stress-controls">
          <label>Shock %
            <input type="number" value={shockPct} onChange={(e) => setShockPct(Number(e.target.value))} className="stress-input" />
          </label>
          <button className="btn btn-secondary btn-sm" onClick={runSimulation} disabled={loading || !portfolioId}>{loading ? "Running…" : "Run engine simulation"}</button>
        </div>
      </div>

      {error && <div className="adv-error" role="alert">{error}</div>}

      <div className="stress-summary">
        <div><span className="label">Portfolio value</span><strong>{totalValue.toLocaleString(undefined,{maximumFractionDigits:2})}</strong></div>
        <div><span className="label">Hypothetical shock</span><strong>{shockPct}%</strong></div>
        <div><span className="label">Estimated P/L impact</span><strong style={{color: totalImpact < 0 ? "#cf222e" : "#1a7f37"}}>{totalImpact.toLocaleString(undefined,{maximumFractionDigits:2})}</strong></div>
      </div>

      <table className="stress-table">
        <thead><tr><th>Holding</th><th>Original ccy</th><th>Base value</th><th>Weight</th><th>Hypothetical impact</th></tr></thead>
        <tbody>
          {rows.map((r) => (
            <tr key={r.ticker}>
              <td>{r.ticker}{r.name ? <span className="muted"> · {r.name}</span> : null}</td>
              <td>{r.currency}</td>
              <td>{r.marketValue.toLocaleString(undefined,{maximumFractionDigits:2})}</td>
              <td>{(r.weight*100).toFixed(2)}%</td>
              <td style={{color: r.impact < 0 ? "#cf222e" : "#1a7f37"}}>{r.impact.toLocaleString(undefined,{maximumFractionDigits:2})}</td>
            </tr>
          ))}
          {rows.length === 0 && <tr><td colSpan={5} className="muted">No holdings to stress.</td></tr>}
        </tbody>
      </table>

      {simResult && (
        <div className="sim-note">
          <strong>Engine simulation (existing endpoint):</strong> expected final value {Number(simResult.expectedFinalValue ?? simResult.expected_final_value ?? 0).toLocaleString(undefined,{maximumFractionDigits:2})},
          VaR {Number(simResult.varDollar ?? simResult.var_dollar ?? 0).toLocaleString(undefined,{maximumFractionDigits:2})},
          CVaR {Number(simResult.cvarDollar ?? simResult.cvar_dollar ?? 0).toLocaleString(undefined,{maximumFractionDigits:2})} (model: {simResult.metadata?.simulationModel || "engine default"}).
        </div>
      )}

      <style>{`
        .stress-card{margin-top:24px;background:var(--bg-surface,#fff);border:1px solid var(--border,#d0d7de);border-radius:12px;padding:20px}
        .stress-header{display:flex;justify-content:space-between;gap:16px;flex-wrap:wrap}
        .stress-header h3{margin:0;font-size:18px}.stress-header p{margin:4px 0 0;color:var(--text-secondary,#57606a);font-size:13px}
        .stress-controls{display:flex;gap:10px;align-items:end;flex-wrap:wrap}
        .stress-controls label{font-size:12px;color:var(--text-secondary,#57606a);display:flex;flex-direction:column;gap:4px}
        .stress-input{width:90px;padding:6px 8px;border:1px solid var(--border,#d0d7de);border-radius:6px;background:var(--bg-canvas,#fff);color:var(--text-primary,#1f2328)}
        .stress-summary{display:grid;grid-template-columns:repeat(auto-fit,minmax(160px,1fr));gap:12px;margin:16px 0}
        .stress-summary .label{display:block;font-size:12px;color:var(--text-secondary,#57606a)}
        .stress-table{width:100%;border-collapse:collapse;font-size:13px}
        .stress-table th,.stress-table td{padding:10px 8px;border-top:1px solid var(--border,#d0d7de);text-align:left}
        .stress-table th{color:var(--text-secondary,#57606a);font-weight:600}
        .muted{color:var(--text-muted,#6e7781)}
        .sim-note{margin-top:14px;padding:12px;border-radius:8px;background:var(--bg-canvas,#f6f8fa);font-size:13px;color:var(--text-secondary,#57606a)}
        @media (max-width:700px){.stress-table{display:block;overflow:auto}}
      `}</style>
    </div>
  );
}
