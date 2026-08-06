import React from "react";

export function SimControlsPanel({
  numSims,
  onNumSimsChange,
  horizonDays,
  onHorizonDaysChange,
  confidence,
  onConfidenceChange,
  isRunning,
  results,
  onRun,
  onReset,
}: {
  numSims: number;
  onNumSimsChange: (n: number) => void;
  horizonDays: number;
  onHorizonDaysChange: (n: number) => void;
  confidence: number;
  onConfidenceChange: (n: number) => void;
  isRunning: boolean;
  results: any;
  onRun: () => void;
  onReset: () => void;
}) {
  return (
    <aside className="sim-controls">
      <div className="sim-controls__title">Parameters</div>

      <div className="form-group">
        <label className="form-label">Simulations</label>
        <select
          className="form-select"
          value={numSims}
          onChange={(e) => onNumSimsChange(Number(e.target.value))}
          disabled={isRunning}
        >
          <option value={1000}>1,000 paths</option>
          <option value={5000}>5,000 paths</option>
          <option value={10000}>10,000 paths</option>
          <option value={50000}>50,000 paths</option>
        </select>
      </div>

      <div className="form-group">
        <label className="form-label">Horizon (trading days)</label>
        <div style={{ display: "flex", gap: 6 }}>
          {[21, 63, 126, 252].map((d) => (
            <button
              key={d}
              className={`btn btn-sm ${horizonDays === d ? "btn-primary" : "btn-secondary"}`}
              style={{ flex: 1, justifyContent: "center", padding: "5px 4px" }}
              onClick={() => onHorizonDaysChange(d)}
              disabled={isRunning}
            >
              {d === 21 ? "1M" : d === 63 ? "3M" : d === 126 ? "6M" : "1Y"}
            </button>
          ))}
        </div>
        <input
          className="form-input"
          type="number"
          value={horizonDays}
          min={1}
          max={1260}
          onChange={(e) => onHorizonDaysChange(Number(e.target.value))}
          disabled={isRunning}
          style={{ marginTop: 4 }}
        />
      </div>

      <div className="form-group">
        <label className="form-label">Confidence Level</label>
        <div style={{ display: "flex", gap: 6 }}>
          {[0.90, 0.95, 0.99].map((c) => (
            <button
              key={c}
              className={`btn btn-sm ${confidence === c ? "btn-primary" : "btn-secondary"}`}
              style={{ flex: 1, justifyContent: "center", padding: "5px 4px" }}
              onClick={() => onConfidenceChange(c)}
              disabled={isRunning}
            >
              {(c * 100).toFixed(0)}%
            </button>
          ))}
        </div>
      </div>

      <div className="sep" />

      {isRunning ? (
        <button
          className="btn btn-danger"
          style={{ width: "100%", justifyContent: "center" }}
          onClick={onReset}
        >
          ✕ Cancel
        </button>
      ) : (
        <button
          className="btn btn-primary"
          style={{ width: "100%", justifyContent: "center" }}
          onClick={onRun}
        >
          ▶ Run Simulation
        </button>
      )}

      {results && !isRunning && (
        <button
          className="btn btn-ghost btn-sm"
          style={{ width: "100%", justifyContent: "center", marginTop: 4 }}
          onClick={onReset}
        >
          ↺ Reset
        </button>
      )}
    </aside>
  );
}