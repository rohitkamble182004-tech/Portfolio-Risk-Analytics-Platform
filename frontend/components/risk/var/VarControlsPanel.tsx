import React from "react";
import { MethodSelector } from "./MethodSelector";

export function VarControlsPanel({
  confidence,
  onConfidenceChange,
  horizon,
  onHorizonChange,
  methods,
  method,
  onMethodChange,
  riskLoading,
  onRunAnalysis,
}: {
  confidence: number;
  onConfidenceChange: (c: number) => void;
  horizon: number;
  onHorizonChange: (h: number) => void;
  methods: { id: string; description: string }[];
  method: string;
  onMethodChange: (m: string) => void;
  riskLoading: boolean;
  onRunAnalysis: () => void;
}) {
  return (
    <aside className="var-controls">
      <div className="var-controls__title">Parameters</div>

      <div className="form-group">
        <label className="form-label">Confidence Level</label>
        <div className="btn-group">
          {[0.90, 0.95, 0.99].map((c) => (
            <button
              key={c}
              className={`btn btn-sm ${confidence === c ? "btn-primary" : "btn-secondary"}`}
              onClick={() => onConfidenceChange(c)}
              disabled={riskLoading}
            >
              {(c * 100).toFixed(0)}%
            </button>
          ))}
        </div>
      </div>

      <div className="form-group">
        <label className="form-label">Time Horizon (days)</label>
        <div className="btn-group">
          {[1, 5, 10, 21].map((d) => (
            <button
              key={d}
              className={`btn btn-sm ${horizon === d ? "btn-primary" : "btn-secondary"}`}
              onClick={() => onHorizonChange(d)}
              disabled={riskLoading}
            >
              {d}d
            </button>
          ))}
        </div>
      </div>

      {methods.length > 0 && (
        <MethodSelector
          methods={methods}
          selected={method}
          onChange={onMethodChange}
        />
      )}

      <button
        className="btn btn-primary var-run-btn"
        onClick={onRunAnalysis}
        disabled={riskLoading}
      >
        {riskLoading ? <span className="spinner" /> : "↻ Run Analysis"}
      </button>
    </aside>
  );
}