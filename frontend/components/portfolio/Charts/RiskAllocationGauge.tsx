import React from "react";

/* ─── Risk Allocation gauge ────────────────────────────────────────────── */
export function RiskAllocationGauge({ metrics }: { metrics: any }) {
  const beta = metrics?.beta;
  const systematicPct = metrics?.systematicRiskPct;
  const idiosyncraticPct = metrics?.idiosyncraticRiskPct;

  const hasSplit = Number.isFinite(systematicPct) && Number.isFinite(idiosyncraticPct);

  if (!hasSplit && !Number.isFinite(beta)) {
    return (
      <div className="empty-state" style={{ padding: "1.25rem 0" }}>
        <p style={{ fontSize: "0.8rem" }}>
          Systematic/idiosyncratic risk split and beta aren&apos;t available for this portfolio yet.
        </p>
      </div>
    );
  }

  return (
    <div className="risk-allocation-gauge">
      {hasSplit && (
        <div className="risk-allocation-gauge__bars">
          {[
            { label: "Systematic Risk", value: systematicPct, color: "var(--blue)" },
            { label: "Idiosyncratic Risk", value: idiosyncraticPct, color: "var(--violet, #8b5cf6)" },
          ].map((row) => (
            <div key={row.label}>
              <div className="risk-allocation-gauge__bar-label">
                <span>{row.label}</span>
                <span>{(row.value * 100).toFixed(0)}%</span>
              </div>
              <div className="risk-allocation-gauge__bar-track">
                <div
                  className="risk-allocation-gauge__bar-fill"
                  style={{
                    width: `${row.value * 100}%`,
                    background: row.color,
                  }}
                />
              </div>
            </div>
          ))}
        </div>
      )}
      {Number.isFinite(beta) && (
        <div className="risk-allocation-gauge__beta">
          <span className="risk-allocation-gauge__beta-value">{beta.toFixed(2)}</span>
          <span className="risk-allocation-gauge__beta-label">beta</span>
        </div>
      )}
    </div>
  );
}