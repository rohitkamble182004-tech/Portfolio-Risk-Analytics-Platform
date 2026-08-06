import React from "react";
import { HoldingsTable } from "../Table/HoldingsTable";
import { SectorExposureChart } from "../Charts/SectorExposureChart";
import { MonteCarloCard } from "../Cards/MonteCarloCard";

export function HoldingsTabContent({
  portfolio,
  metrics,
  onRemoveHolding,
}: {
  portfolio: any;
  metrics: any;
  onRemoveHolding: (id: string) => void;
}) {
  return (
    <div className="holdings-tab">
      <div className="table-responsive">
        <HoldingsTable holdings={portfolio.holdings || []} onRemove={onRemoveHolding} />
      </div>
      <div className="grid-2">
        <div className="card">
          <div className="card-title">Exposure by Sector</div>
          <SectorExposureChart holdings={portfolio.holdings || []} />
        </div>
        <div className="card">
          <div className="card-title">Monte Carlo Simulation</div>
          <MonteCarloCard portfolioId={portfolio.id} monteCarlo={(metrics as any)?.monteCarlo} />
        </div>
      </div>
    </div>
  );
}