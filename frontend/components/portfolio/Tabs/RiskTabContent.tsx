import React from "react";
import { MetricRow } from "../Cards/MetricRow";
import { RiskAllocationGauge } from "../Charts/RiskAllocationGauge";
import { safeNumber } from "../../../utils/dataAdapter";

export function RiskTabContent({
  riskLoading,
  metrics,
  fmt,
  onAddHolding,
}: {
  riskLoading: boolean;
  metrics: any;
  fmt: (n: number) => string;
  onAddHolding: () => void;
}) {
  return (
    <div className="risk-tab">
      {riskLoading ? (
        <div className="loading-state">
          <span className="spinner" style={{ width: 28, height: 28 }} />
        </div>
      ) : metrics ? (
        <div className="grid-2">
          <div className="card">
            <div className="card-title">Value at Risk</div>
            {metrics?.var && (
              <MetricRow
                label={`VaR ${(safeNumber(metrics.var.confidenceLevel) * 100).toFixed(0)}%`}
                value={fmt(safeNumber(metrics.var.varDollar))}
                color="var(--red-bright)"
              />
            )}
            {metrics?.cvar && (
              <MetricRow
                label={`CVaR ${(safeNumber(metrics.cvar.confidenceLevel) * 100).toFixed(0)}%`}
                value={fmt(safeNumber(metrics.cvar.cvarDollar))}
                color="var(--orange)"
              />
            )}
          </div>
          <div className="card">
            <div className="card-title">Risk-Adjusted Metrics</div>
            <MetricRow
              label="Sharpe Ratio"
              value={metrics.sharpeRatio != null && Number.isFinite(metrics.sharpeRatio) ? metrics.sharpeRatio.toFixed(3) : "—"}
              color={
                metrics.sharpeRatio != null && Number.isFinite(metrics.sharpeRatio) && metrics.sharpeRatio > 1
                  ? "var(--green-bright)"
                  : "var(--yellow-bright)"
              }
              tooltip="Excess return per unit of volatility"
            />
            <MetricRow
              label="Sortino Ratio"
              value={metrics.sortinoRatio != null && Number.isFinite(metrics.sortinoRatio) ? metrics.sortinoRatio.toFixed(3) : "—"}
              tooltip="Downside risk-adjusted return"
            />
            <MetricRow
              label="Max Drawdown"
              value={
                metrics.maxDrawdown != null && Number.isFinite(metrics.maxDrawdown)
                  ? `${(Math.abs(metrics.maxDrawdown) * 100).toFixed(2)}%`
                  : "—"
              }
              color="var(--red-bright)"
            />
            <MetricRow
              label="Ann. Volatility"
              value={
                metrics.annualizedVolatility != null && Number.isFinite(metrics.annualizedVolatility)
                  ? `${(metrics.annualizedVolatility * 100).toFixed(2)}%`
                  : "—"
              }
            />
            <MetricRow
              label="Ann. Return"
              value={
                metrics.annualizedReturn != null && Number.isFinite(metrics.annualizedReturn)
                  ? `${(metrics.annualizedReturn * 100).toFixed(2)}%`
                  : "—"
              }
              color={
                metrics.annualizedReturn != null && Number.isFinite(metrics.annualizedReturn) && metrics.annualizedReturn > 0
                  ? "var(--green-bright)"
                  : "var(--red-bright)"
              }
            />
          </div>
          <div className="card">
            <div className="card-title">Risk Allocation</div>
            <RiskAllocationGauge metrics={metrics} />
          </div>
        </div>
      ) : (
        <div className="empty-state">
          <h3>Risk Analysis</h3>
          <p>Add at least one holding to calculate portfolio risk.</p>
          <button className="btn btn-primary" onClick={onAddHolding}>
            + Add Holding
          </button>
        </div>
      )}
    </div>
  );
}