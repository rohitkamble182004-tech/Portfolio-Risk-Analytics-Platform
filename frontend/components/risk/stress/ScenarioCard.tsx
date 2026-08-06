import React from "react";

/* ─── Stress Scenario Card ──────────────────────────────────────────────── */
export function ScenarioCard({
  scenario,
  isActive,
  onClick,
}: {
  scenario: any;
  isActive: boolean;
  onClick: () => void;
}) {
  return (
    <button
      className={`scenario-card ${isActive ? "active" : ""}`}
      onClick={onClick}
    >
      <div className="scenario-card__header">
        <span className="scenario-card__icon">{scenario.icon}</span>
        <span className="scenario-card__name">{scenario.name}</span>
      </div>
      <div className="scenario-card__desc">{scenario.description}</div>
      <div className="scenario-card__impact">
        <span className="scenario-card__impact-label">Est. Impact</span>
        <span className={`scenario-card__impact-value ${scenario.impact >= 0 ? "negative" : "positive"}`}>
          {scenario.impact >= 0 ? "-" : "+"}
          {Math.abs(scenario.impact).toFixed(1)}%
        </span>
      </div>
    </button>
  );
}