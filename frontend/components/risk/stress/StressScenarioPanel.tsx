import React from "react";
import { ScenarioCard } from "./ScenarioCard";

export function StressScenarioPanel({
  scenarios,
  activeScenario,
  onSelectScenario,
  onRunScenario,
}: {
  scenarios: any[];
  activeScenario: string | null;
  onSelectScenario: (id: string) => void;
  onRunScenario: () => void;
}) {
  return (
    <aside className="stress-scenarios">
      <div className="stress-scenarios__title">Scenarios</div>
      <div className="stress-scenarios__list">
        {scenarios.map((s) => (
          <ScenarioCard
            key={s.id}
            scenario={s}
            isActive={activeScenario === s.id}
            onClick={() => onSelectScenario(s.id)}
          />
        ))}
      </div>
      <button
        className="btn btn-primary stress-run-btn"
        onClick={onRunScenario}
      >
        ▶ Run Scenario
      </button>
    </aside>
  );
}