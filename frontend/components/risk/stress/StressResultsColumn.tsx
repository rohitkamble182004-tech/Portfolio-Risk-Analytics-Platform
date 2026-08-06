import React from "react";
import { StressResult } from "./StressResult";

export function StressResultsColumn({
  result,
  portfolio,
  scenario,
}: {
  result: any;
  portfolio: any;
  scenario: any;
}) {
  return (
    <div className="stress-results">
      {result ? (
        <StressResult portfolio={portfolio} scenario={scenario} result={result} />
      ) : (
        <div className="stress-placeholder">
          <svg width="48" height="48" viewBox="0 0 24 24" fill="none" stroke="currentColor" strokeWidth="1.2" opacity="0.25">
            <line x1="18" y1="20" x2="18" y2="10" />
            <line x1="12" y1="20" x2="12" y2="4" />
            <line x1="6" y1="20" x2="6" y2="14" />
          </svg>
          <p>Select a scenario and click <span style={{ color: "var(--cyan)" }}>Run Scenario</span></p>
        </div>
      )}
    </div>
  );
}