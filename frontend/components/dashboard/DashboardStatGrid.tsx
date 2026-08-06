import React from "react";
import { StatCard } from "./StatCard";

export function DashboardStatGrid({
  portfolios,
  totalValue,
  avgReturn,
  totalPositions,
  isLoadingRisk,
  aggregatedVaR,
  aggregatedSharpe,
  lastUpdated,
  fmtCurrency,
}: {
  portfolios: any[];
  totalValue: number;
  avgReturn: number;
  totalPositions: number;
  isLoadingRisk: boolean;
  aggregatedVaR: number | null;
  aggregatedSharpe: number | null;
  lastUpdated: string;
  fmtCurrency: (value: number | null) => string;
}) {
  return (
    <div className="stat-grid">
      <StatCard
        label="Total AUM"
        value={new Intl.NumberFormat("en-US", {
          style: "currency",
          currency: "USD",
          notation: "compact",
          maximumFractionDigits: 2,
        }).format(totalValue || 0)}
        sub={`${Array.isArray(portfolios) ? portfolios.length : 0} portfolio${Array.isArray(portfolios) && portfolios.length !== 1 ? "s" : ""}`}
      />
      <StatCard
        label="Avg. Return"
        value={avgReturn !== 0 ? `${avgReturn >= 0 ? "+" : ""}${avgReturn.toFixed(2)}%` : "—"}
        accent={avgReturn >= 0 ? "var(--green-bright)" : "var(--red-bright)"}
        delta={avgReturn !== 0 ? avgReturn : undefined}
        deltaLabel="YTD"
      />
      <StatCard
        label="Active Positions"
        value={totalPositions.toString()}
        sub="across all portfolios"
      />
      <StatCard
        label="Portfolio VaR (95%)"
        value={isLoadingRisk ? "Loading..." : fmtCurrency(aggregatedVaR)}
        sub="1-day horizon"
        accent="var(--red-bright)"
      />
      <StatCard
        label="Sharpe Ratio"
        value={isLoadingRisk ? "Loading..." : (aggregatedSharpe != null && Number.isFinite(aggregatedSharpe) ? aggregatedSharpe.toFixed(3) : "—")}
        sub="risk-adjusted return"
        accent="var(--cyan)"
      />
      <StatCard
        label="Last Updated"
        value={lastUpdated}
        sub="market prices"
      />
    </div>
  );
}