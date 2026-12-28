import React from "react";
import type { PortfolioPageTab } from "../../../hooks/usePortfolioPage";

const TABS: { key: PortfolioPageTab; label: string }[] = [
  { key: "holdings", label: "Holdings" },
  { key: "risk", label: "Risk Analysis" },
  { key: "allocation", label: "Allocation" },
  { key: "performance", label: "Performance" },
  { key: "transactions", label: "Transactions" },
];

export function PortfolioTabBar({
  active,
  onChange,
}: {
  active: PortfolioPageTab;
  onChange: (tab: PortfolioPageTab) => void;
}) {
  return (
    <div className="tabs">
      {TABS.map((t) => (
        <button
          key={t.key}
          className={`tab ${active === t.key ? "active" : ""}`}
          onClick={() => onChange(t.key)}
        >
          {t.label}
        </button>
      ))}
    </div>
  );
}