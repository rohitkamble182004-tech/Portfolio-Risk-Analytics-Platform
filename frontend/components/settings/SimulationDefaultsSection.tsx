import React from "react";
import { SettingRow } from "./SettingRow";

export function SimulationDefaultsSection({
  defaultSims,
  onDefaultSimsChange,
  defaultHorizon,
  onDefaultHorizonChange,
  defaultConfidence,
  onDefaultConfidenceChange,
}: {
  defaultSims: number;
  onDefaultSimsChange: (n: number) => void;
  defaultHorizon: number;
  onDefaultHorizonChange: (n: number) => void;
  defaultConfidence: number;
  onDefaultConfidenceChange: (n: number) => void;
}) {
  return (
    <div className="settings-section">
      <div className="settings-section__title">Simulation Defaults</div>
      <div className="settings-section__desc">
        Default values used for Monte Carlo simulations
      </div>

      <SettingRow
        label="Default Simulations"
        description="Number of simulation paths to run by default"
      >
        <select
          className="form-select"
          value={defaultSims}
          onChange={(e) => onDefaultSimsChange(Number(e.target.value))}
        >
          <option value={1000}>1,000 paths</option>
          <option value={5000}>5,000 paths</option>
          <option value={10000}>10,000 paths</option>
          <option value={50000}>50,000 paths</option>
        </select>
      </SettingRow>

      <SettingRow
        label="Time Horizon"
        description="Default forecast period in trading days"
      >
        <select
          className="form-select"
          value={defaultHorizon}
          onChange={(e) => onDefaultHorizonChange(Number(e.target.value))}
        >
          <option value={21}>1 Month (21 days)</option>
          <option value={63}>3 Months (63 days)</option>
          <option value={126}>6 Months (126 days)</option>
          <option value={252}>1 Year (252 days)</option>
        </select>
      </SettingRow>

      <SettingRow
        label="Confidence Level"
        description="Default confidence interval for VaR/CVaR"
      >
        <div className="btn-group">
          {[0.90, 0.95, 0.99].map((c) => (
            <button
              key={c}
              className={`btn btn-sm ${defaultConfidence === c ? "btn-primary" : "btn-secondary"}`}
              onClick={() => onDefaultConfidenceChange(c)}
            >
              {(c * 100).toFixed(0)}%
            </button>
          ))}
        </div>
      </SettingRow>
    </div>
  );
}