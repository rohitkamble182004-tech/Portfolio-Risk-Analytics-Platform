import React from "react";
import Link from "next/link";

export function SimPortfolioSelectorBar({
  portfolios,
  portfoliosLoading,
  selectedId,
  onSelect,
  selectedPortfolio,
  totalMarketValue,
  fmtC,
}: {
  portfolios: any[];
  portfoliosLoading: boolean;
  selectedId: string | null;
  onSelect: (id: string | null) => void;
  selectedPortfolio: any;
  totalMarketValue: number;
  fmtC: (n: number) => string;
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
              {p.name} ({fmtC(p.totalValue)})
            </option>
          ))}
        </select>
      )}
      {selectedPortfolio && (
        <span style={{ fontSize: "0.78rem", color: "var(--text-muted)", fontFamily: "var(--font-mono)" }}>
          {selectedPortfolio.holdingCount} holdings · {fmtC(totalMarketValue)}
        </span>
      )}
    </div>
  );
}