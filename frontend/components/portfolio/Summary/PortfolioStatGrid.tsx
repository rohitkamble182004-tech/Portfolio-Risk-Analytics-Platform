import React from "react";
import { safeNumber } from "../../../utils/dataAdapter";

export function PortfolioStatGrid({
  portfolio,
  metrics,
  fmt,
}: {
  portfolio: any;
  metrics: any;
  fmt: (n: number) => string;
}) {
  return (
    <div className="stat-grid">
      <div className="stat-card stat-card--accent">
        <div className="stat-card__label">Market Value</div>
        <div className="stat-card__value">{fmt(safeNumber(portfolio.totalValue))}</div>
      </div>
      <div className="stat-card">
        <div className="stat-card__label">Total Cost</div>
        <div className="stat-card__value" style={{ color: "var(--text-secondary)" }}>
          {fmt(safeNumber(portfolio.totalCost))}
        </div>
      </div>
      <div className="stat-card">
        <div className="stat-card__label">P&amp;L</div>
        <div className="stat-card__value" style={{
          color: safeNumber(portfolio.totalGainLossPct) >= 0 ? "var(--green-bright)" : "var(--red-bright)"
        }}>
          {safeNumber(portfolio.totalGainLossPct) >= 0 ? "+" : ""}
          {fmt(safeNumber(portfolio.totalGainLoss))}
        </div>
      </div>
      <div className="stat-card">
        <div className="stat-card__label">Return</div>
        <div className="stat-card__value" style={{
          color: safeNumber(portfolio.totalGainLossPct) >= 0 ? "var(--green-bright)" : "var(--red-bright)"
        }}>
          {safeNumber(portfolio.totalGainLossPct) >= 0 ? "+" : ""}
          {safeNumber(portfolio.totalGainLossPct).toFixed(2)}%
        </div>
      </div>
      <div className="stat-card stat-card--highlight">
        <div className="stat-card__label">VaR 95% (1d)</div>
        <div className="stat-card__value" style={{ color: "var(--red-bright)" }}>
          {metrics?.var && Number.isFinite(metrics.var.varDollar) && metrics.var.varDollar > 0
            ? fmt(metrics.var.varDollar)
            : (metrics?.var && Number.isFinite(metrics.var.varDollar) ? fmt(metrics.var.varDollar) : "—")}
        </div>
        {metrics?.var && Number.isFinite(metrics.var.varDollar) && metrics.var.varPct != null && Number.isFinite(metrics.var.varPct) && (
          <div className="stat-card__sub">{Math.abs(metrics.var.varPct * 100).toFixed(2)}% of NAV</div>
        )}
        {(!metrics?.var || !Number.isFinite(metrics.var?.varDollar)) && (
          <div className="stat-card__sub">Run risk analysis</div>
        )}
      </div>
      <div className="stat-card stat-card--highlight">
        <div className="stat-card__label">CVaR 95% (1d)</div>
        <div className="stat-card__value" style={{ color: "var(--red-bright)" }}>
          {metrics?.cvar && Number.isFinite(metrics.cvar.cvarDollar) && metrics.cvar.cvarDollar > 0
            ? fmt(metrics.cvar.cvarDollar)
            : "—"}
        </div>
      </div>
    </div>
  );
}