import React from "react";
import Link from "next/link";
import { safeCurrency } from "../../../utils/dataAdapter";

export function PortfolioSelectorBar({
  portfolios,
  portfoliosLoading,
  selectedId,
  onSelect,
  selectedPortfolio,
  totalValue,
}: {
  portfolios: any[];
  portfoliosLoading: boolean;
  selectedId: string | null;
  onSelect: (id: string | null) => void;
  selectedPortfolio: any;
  totalValue: number;
}) {
  return (
    <div className="sim-selector-bar">
      <span className="form-label" style={{ whiteSpace: "nowrap" }}>Portfolio</span>
      {portfoliosLoading ? (
        <span className="spinner" style={{ width: 16, height: 16 }} />
      ) : portfolios.length === 0 ? (
        <Link href="/portfolio" className="btn btn-secondary btn-sm">
          Create a portfolio first →
        </Link>
      ) : (
        <select
          className="form-select"
          style={{ maxWidth: 300 }}
          value={selectedId ?? ""}
          onChange={(e) => onSelect(e.target.value || null)}
        >
          <option value="">— Select portfolio —</option>
          {portfolios.map((p) => (
            <option key={p.id} value={p.id}>
              {p.name} ({safeCurrency(p.totalValue)})
            </option>
          ))}
        </select>
      )}
      {selectedPortfolio && (
        <span className="selector-meta">
          {selectedPortfolio.holdingCount || 0} holdings · {safeCurrency(totalValue)}
        </span>
      )}
    </div>
  );
}