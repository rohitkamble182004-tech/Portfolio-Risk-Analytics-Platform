import React from "react";
import { SettingRow } from "./SettingRow";

export function SystemInfoSection({
  defaults,
  formatNumber,
}: {
  defaults: {
    num_simulations: number;
    max_simulations: number;
    time_horizon: number;
    confidence_level: number;
  } | null;
  formatNumber: (value: number | undefined | null) => string;
}) {
  return (
    <div className="settings-section">
      <div className="settings-section__title">System</div>
      <div className="settings-section__desc">
        Application information and defaults
      </div>

      {defaults && (
        <>
          <SettingRow
            label="Max Simulations"
            description="Maximum allowed simulation paths"
          >
            <span className="badge badge-neutral">{formatNumber(defaults.max_simulations)}</span>
          </SettingRow>
          <SettingRow
            label="Default Simulations"
            description="Server-side default"
          >
            <span className="badge badge-neutral">{formatNumber(defaults.num_simulations)}</span>
          </SettingRow>
          <SettingRow
            label="Default Horizon"
            description="Server-side default"
          >
            <span className="badge badge-neutral">{defaults.time_horizon || "—"} days</span>
          </SettingRow>
          <SettingRow
            label="API Status"
            description="Backend service status"
          >
            <span className="badge badge-green">● Online</span>
          </SettingRow>
        </>
      )}
    </div>
  );
}