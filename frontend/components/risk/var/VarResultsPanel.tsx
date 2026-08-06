import React from "react";
import { RiskMetricCard } from "./RiskMetricCard";
import { fmtCurrency, fmtPercent } from "../../../utils/formatters/varPageFormatters";

export function VarResultsPanel({
  riskLoading,
  riskError,
  varData,
  cvarData,
  metrics,
  confidence,
}: {
  riskLoading: boolean;
  riskError: string | null | undefined;
  varData: any;
  cvarData: any;
  metrics: any;
  confidence: number;
}) {
  return (
    <div className="var-results">
      {riskLoading ? (
        <div className="var-loading">
          <span className="spinner" style={{ width: 32, height: 32 }} />
          <p>Calculating risk metrics...</p>
        </div>
      ) : riskError ? (
        <div className="alert alert-error">
          <svg width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="2">
            <circle cx="12" cy="12" r="10" />
            <line x1="12" y1="8" x2="12" y2="12" />
            <line x1="12" y1="16" x2="12.01" y2="16" />
          </svg>
          {riskError}
        </div>
      ) : varData ? (
        <div className="var-results__inner">
          {/* VaR / CVaR Cards */}
          <div className="var-grid">
            <RiskMetricCard
              label={`VaR ${(confidence * 100).toFixed(0)}%`}
              value={fmtCurrency(varData.varDollar)}
              sub={`${fmtPercent(varData.varPct)} of portfolio value`}
              color="var(--red-bright)"
              tooltip="Maximum expected loss over the specified time horizon at the given confidence level"
            />
            <RiskMetricCard
              label={`CVaR ${(confidence * 100).toFixed(0)}%`}
              value={cvarData ? fmtCurrency(cvarData.cvarDollar) : "—"}
              sub={cvarData ? `${fmtPercent(cvarData.cvarPct)} of portfolio value` : undefined}
              color="var(--orange)"
              tooltip="Expected loss beyond the VaR threshold"
            />
            <RiskMetricCard
              label="Sharpe Ratio"
              value={metrics.sharpeRatio != null && Number.isFinite(metrics.sharpeRatio) ? metrics.sharpeRatio.toFixed(3) : "—"}
              sub="Risk-adjusted return"
              color="var(--cyan)"
            />
            <RiskMetricCard
              label="Sortino Ratio"
              value={metrics.sortinoRatio != null && Number.isFinite(metrics.sortinoRatio) ? metrics.sortinoRatio.toFixed(3) : "—"}
              sub="Downside risk-adjusted return"
              color="var(--blue)"
            />
          </div>

          {/* Additional Metrics */}
          <div className="var-metrics-grid">
            <RiskMetricCard
              label="Max Drawdown"
              value={metrics.maxDrawdown != null && Number.isFinite(metrics.maxDrawdown) ? `${(Math.abs(metrics.maxDrawdown) * 100).toFixed(2)}%` : "—"}
              sub="Peak to trough decline"
              color="var(--red-bright)"
            />
            <RiskMetricCard
              label="Annualized Volatility"
              value={metrics.annualizedVolatility != null && Number.isFinite(metrics.annualizedVolatility) ? `${(metrics.annualizedVolatility * 100).toFixed(2)}%` : "—"}
              sub="Standard deviation of returns"
            />
            <RiskMetricCard
              label="Annualized Return"
              value={metrics.annualizedReturn != null && Number.isFinite(metrics.annualizedReturn) ? `${(metrics.annualizedReturn * 100).toFixed(2)}%` : "—"}
              sub="Average annual return"
              color={metrics.annualizedReturn != null && Number.isFinite(metrics.annualizedReturn) && metrics.annualizedReturn > 0 ? "var(--green-bright)" : "var(--red-bright)"}
            />
            <RiskMetricCard
              label="Correlation Matrix"
              value={metrics.correlationMatrix ? `${metrics.correlationMatrix.length}×${metrics.correlationMatrix[0]?.length || 0}` : "—"}
              sub={`${metrics.tickers?.length || 0} assets`}
            />
          </div>

          {/* Method Info */}
          <div className="card" style={{ padding: 16 }}>
            <div className="card-title">Method Details</div>
            <div className="method-badges">
              <span className="badge badge-cyan">Method: {varData.method || "historical"}</span>
              <span className="badge badge-neutral">Confidence: {(varData.confidenceLevel * 100).toFixed(0)}%</span>
              <span className="badge badge-neutral">Horizon: {varData.timeHorizon} day{varData.timeHorizon > 1 ? "s" : ""}</span>
            </div>
            <p className="method-desc">
              {varData.method === "historical"
                ? "Historical simulation uses empirical return distribution from the lookback period."
                : "Parametric method assumes normally distributed returns with EWMA covariance estimation."}
            </p>
          </div>
        </div>
      ) : (
        <div className="empty-state">
          <div className="empty-state__icon">📈</div>
          <h3>No risk data available</h3>
          <p>Run the analysis to calculate VaR and CVaR metrics.</p>
        </div>
      )}
    </div>
  );
}