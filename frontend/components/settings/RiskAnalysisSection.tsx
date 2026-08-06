import React from "react";
import { SettingRow } from "./SettingRow";

export function RiskAnalysisSection({
  defaultMethod,
  onDefaultMethodChange,
}: {
  defaultMethod: string;
  onDefaultMethodChange: (m: string) => void;
}) {
  return (
    <div className="settings-section">
      <div className="settings-section__title">Risk Analysis</div>
      <div className="settings-section__desc">
        Default risk calculation settings
      </div>

      <SettingRow
        label="VaR Method"
        description="Default method for VaR calculation"
      >
        <select
          className="form-select"
          value={defaultMethod}
          onChange={(e) => onDefaultMethodChange(e.target.value)}
        >
          <option value="historical">Historical Simulation</option>
          <option value="parametric">Parametric (EWMA)</option>
        </select>
      </SettingRow>

      <SettingRow
        label="Lookback Period"
        description="Historical data window for risk calculation"
      >
        <select className="form-select" defaultValue="252">
          <option value={63}>3 Months (63 days)</option>
          <option value={126}>6 Months (126 days)</option>
          <option value={252}>1 Year (252 days)</option>
          <option value={504}>2 Years (504 days)</option>
        </select>
      </SettingRow>
    </div>
  );
}