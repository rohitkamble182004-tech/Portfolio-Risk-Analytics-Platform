import React from "react";
import Link from "next/link";
import { safeNumber } from "../../../utils/dataAdapter";
import { MetricRow } from "./MetricRow";

/* ─── Monte Carlo Simulation summary ─────────────────────────────────────── */
export function MonteCarloCard({ portfolioId, monteCarlo }: { portfolioId: string; monteCarlo?: any }) {
  if (!monteCarlo) {
    return (
      <div className="empty-state" style={{ padding: "1.25rem 0" }}>
        <div className="empty-state__icon">🎲</div>
        <h3 style={{ fontSize: "0.95rem" }}>No simulation yet</h3>
        <p style={{ fontSize: "0.8rem" }}>
          Run a Monte Carlo simulation to see best / worst / median case outcomes here.
        </p>
        <Link
          href={`/simulation?portfolioId=${portfolioId}`}
          className="btn btn-primary btn-sm"
          style={{ marginTop: 10 }}
        >
          Run Simulation
        </Link>
      </div>
    );
  }

  const fmtPct = (n: number) => `${n >= 0 ? "+" : ""}${(n * 100).toFixed(1)}%`;

  return (
    <div style={{ display: "flex", flexDirection: "column", gap: 10 }}>
      <p style={{ fontSize: "0.78rem", color: "var(--text-muted)" }}>
        {monteCarlo.iterations?.toLocaleString?.() ?? monteCarlo.iterations} iterations based on
        current volatility clusters.
      </p>
      <MetricRow label="Best Case (5%)" value={fmtPct(safeNumber(monteCarlo.bestCase))} color="var(--green-bright)" />
      <MetricRow label="Median Case" value={fmtPct(safeNumber(monteCarlo.median))} />
      <MetricRow label="Worst Case (5%)" value={fmtPct(safeNumber(monteCarlo.worstCase))} color="var(--red-bright)" />
    </div>
  );
}