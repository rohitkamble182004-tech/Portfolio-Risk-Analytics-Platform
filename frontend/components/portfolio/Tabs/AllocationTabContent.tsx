import React from "react";
import { AllocationDonut, DONUT_COLORS } from "../Charts/AllocationDonut";
import { safeNumber } from "../../../utils/dataAdapter";

export function AllocationTabContent({ portfolio }: { portfolio: any }) {
  return (
    <div className="grid-2">
      <div className="card">
        <div className="card-title">Holdings Allocation</div>
        <AllocationDonut holdings={portfolio.holdings || []} />
      </div>
      <div className="card">
        <div className="card-title">Asset Class Breakdown</div>
        {(() => {
          const byClass: Record<string, number> = {};
          const holdings = portfolio.holdings || [];
          const total = holdings.reduce((s: number, h: any) => s + safeNumber(h.marketValue), 0);
          holdings.forEach((h: any) => {
            byClass[h.assetClass] = (byClass[h.assetClass] || 0) + safeNumber(h.marketValue);
          });
          return Object.entries(byClass).map(([cls, val], i) => (
            <div key={cls} style={{ marginBottom: 10 }}>
              <div className="asset-class-row">
                <span className="asset-class-row__label">{cls}</span>
                <span className="asset-class-row__value">
                  {total > 0 ? ((val / total) * 100).toFixed(1) : "0"}%
                </span>
              </div>
              <div className="asset-class-row__track">
                <div
                  className="asset-class-row__fill"
                  style={{
                    width: total > 0 ? `${(val / total) * 100}%` : "0%",
                    background: DONUT_COLORS[i % DONUT_COLORS.length],
                  }}
                />
              </div>
            </div>
          ));
        })()}
      </div>
    </div>
  );
}