import React from "react";

/* ─── Loading state ────────────────────────────────────────────────────── */
export function SettingsLoading() {
  return (
    <div className="settings-container">
      <div className="settings-section">
        <div className="settings-section__title">Loading Settings...</div>
        <div className="settings-loading__spinner">
          <span className="spinner" style={{ width: 32, height: 32 }} />
        </div>
      </div>
    </div>
  );
}