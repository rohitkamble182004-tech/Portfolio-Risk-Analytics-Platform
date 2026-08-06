import React from "react";
import { SettingRow } from "./SettingRow";

export function DisplaySection() {
  return (
    <div className="settings-section">
      <div className="settings-section__title">Display</div>
      <div className="settings-section__desc">
        UI preferences and display options
      </div>

      <SettingRow
        label="Currency Display"
        description="Default currency for all values"
      >
        <select className="form-select" defaultValue="USD">
          <option>USD</option>
          <option>EUR</option>
          <option>GBP</option>
          <option>INR</option>
        </select>
      </SettingRow>

      <SettingRow
        label="Dark Mode"
        description="Switch between light and dark theme"
      >
        <div className="btn-group">
          <button className="btn btn-secondary btn-sm">Light</button>
          <button className="btn btn-primary btn-sm">Dark</button>
          <button className="btn btn-secondary btn-sm">System</button>
        </div>
      </SettingRow>
    </div>
  );
}