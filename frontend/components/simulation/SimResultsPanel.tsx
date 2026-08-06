import React from "react";
import { SimStat } from "./SimStat";
import { PathsFanChart } from "./PathsFanChart";

export function SimResultsPanel({
  error,
  isRunning,
  numSims,
  results,
  confidence,
  fmtC,
}: {
  error: string | null | undefined;
  isRunning: boolean;
  numSims: number;
  results: any;
  confidence: number;
  fmtC: (n: number) => string;
}) {
  return (
    <div className="sim-results">
      {error && (
        <div className="alert alert-error animate-in" style={{ marginBottom: 14 }}>
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2"><circle cx="12" cy="12" r="10" /><line x1="12" y1="8" x2="12" y2="12" /><line x1="12" y1="16" x2="12.01" y2="16" /></svg>
          {error}
        </div>
      )}

      {isRunning && (
        <div className="sim-running animate-in">
          <div className="sim-running__dots">
            {[0, 1, 2, 3].map((i) => (
              <div
                key={i}
                className="sim-running__dot"
                style={{ animationDelay: `${i * 0.15}s` }}
              />
            ))}
          </div>
          <p style={{ color: "var(--text-secondary)", fontSize: "0.9rem" }}>
            Running {numSims?.toLocaleString() || "5,000"} simulations…
          </p>
          <p style={{ color: "var(--text-muted)", fontSize: "0.78rem", fontFamily: "var(--font-mono)" }}>
            This may take a few seconds
          </p>
        </div>
      )}

      {!results && !isRunning && !error && (
        <div className="sim-placeholder">
          <svg width="40" height="40" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.2" opacity="0.25">
            <polyline points="22 12 18 12 15 21 9 3 6 12 2 12" />
          </svg>
          <p style={{ color: "var(--text-muted)", fontSize: "0.85rem", marginTop: 12 }}>
            Configure parameters and click{" "}
            <span style={{ color: "var(--cyan)" }}>Run Simulation</span>
          </p>
        </div>
      )}

      {results && !isRunning && (
        <div style={{ display: "flex", flexDirection: "column", gap: 16 }} className="animate-in">
          <div style={{ display: "grid", gridTemplateColumns: "repeat(3, 1fr)", gap: 10 }}>
            <SimStat
              label="Expected Value"
              value={results.expectedFinalValue != null && Number.isFinite(results.expectedFinalValue) ? fmtC(results.expectedFinalValue) : "—"}
              accent="var(--cyan)"
            />
            <SimStat
              label="Median Value"
              value={results.finalValues?.p50 != null && Number.isFinite(results.finalValues.p50) ? fmtC(results.finalValues.p50) : "—"}
            />
            <SimStat
              label={`VaR ${(confidence * 100).toFixed(0)}%`}
              value={results.varDollar != null && Number.isFinite(results.varDollar) ? `-${fmtC(results.varDollar)}` : "—"}
              accent="var(--red-bright)"
            />
            <SimStat
              label="P5 Outcome"
              value={results.finalValues?.p5 != null && Number.isFinite(results.finalValues.p5) ? fmtC(results.finalValues.p5) : "—"}
              accent="var(--red-bright)"
            />
            <SimStat
              label="P95 Outcome"
              value={results.finalValues?.p95 != null && Number.isFinite(results.finalValues.p95) ? fmtC(results.finalValues.p95) : "—"}
              accent="var(--green-bright)"
            />
            <SimStat
              label="Prob. of Loss"
              value={results.probabilityOfLoss != null && Number.isFinite(results.probabilityOfLoss) ? `${(results.probabilityOfLoss * 100).toFixed(1)}%` : "—"}
              accent={results.probabilityOfLoss != null && results.probabilityOfLoss > 0.2 ? "var(--red-bright)" : "var(--yellow-bright)"}
            />
          </div>

          <div style={{ display: "flex", gap: 12, flexWrap: "wrap" }}>
            <span className="badge badge-neutral">{results.numSimulations?.toLocaleString() || "0"} paths</span>
            <span className="badge badge-neutral">{results.timeHorizon || 0}d horizon</span>
            <span className="badge badge-neutral">GBM</span>
          </div>

          <div className="card" style={{ padding: 16 }}>
            <div className="card-title">Portfolio Path Percentiles</div>
            <PathsFanChart
              pathsSample={results.pathsSample || []}
              initialValue={results.initialValue || 0}
            />
            <div style={{ display: "flex", gap: 16, marginTop: 10, flexWrap: "wrap" }}>
              {[
                { label: "P95", color: "var(--cyan)", dash: true },
                { label: "P75", color: "var(--cyan)", dash: false },
                { label: "P50 (Median)", color: "var(--cyan)", bold: true },
                { label: "P25", color: "var(--red-bright)", dash: false },
                { label: "P5", color: "var(--red-bright)", dash: true },
              ].map((l) => (
                <div key={l.label} style={{ display: "flex", alignItems: "center", gap: 6, fontSize: "0.72rem" }}>
                  <div style={{ width: 20, height: 1.5, background: l.color, opacity: l.dash ? 0.5 : 1 }} />
                  <span style={{ color: "var(--text-muted)" }}>{l.label}</span>
                </div>
              ))}
            </div>
          </div>
        </div>
      )}
    </div>
  );
}